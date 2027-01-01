using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static PracticePiece.Kind;
using static DodgeDrill.Attack;

/// <summary>회피 훈련의 연속 공격과 체스판 광역기를 조율하고 한 번의 공격마다 결과를 기록한다.</summary>
internal sealed class DodgeDrill : System.IDisposable
{
    public const int MaxLives = 5;

    internal enum Attack
    {
        Cross, RookWall, Scissors, BishopWall, Chase, Fork, PawnRank, PawnFile, Pincer,
        Charge, Gate, Fan, Pair, Trap, Flank, Snipe, ReturnRook, Footprints, Pressure,
        Check, Invert, Files, Ranks, Lattice, Large, Smash, March
    }

    static bool Tracks(Attack attack) => attack is Chase or Charge or Snipe;

    // 예고부터 중심 타격까지의 시간과 다음 예고가 시작되는 간격은 서로 다르다.
    readonly struct Beat
    {
        public readonly Attack attack;
        public readonly float warning, interval;

        public Beat(Attack attack, float warning, float interval)
        {
            this.attack = attack;
            this.warning = warning;
            this.interval = interval;
        }
    }

    readonly Beat[][] pieceChains =
    {
        new Beat[] { new(Cross, .93f, .61f), new(Chase, 1.02f, .84f), new(Scissors, .8f, 1.04f), new(Footprints, 1, 1.3f) },
        new Beat[] { new(PawnRank, .92f, .98f), new(Fork, .83f, .69f), new(Charge, 1.01f, 1.18f) },
        new Beat[] { new(BishopWall, .85f, .6f), new(Cross, .79f, .58f), new(Pincer, .78f, 1.1f), new(Pressure, 1.08f, 1.4f) },
        new Beat[] { new(Fork, .82f, .56f), new(Scissors, .74f, .96f), new(ReturnRook, .98f, 1.28f) },
        new Beat[] { new(PawnFile, .86f, .97f), new(Pair, .9f, .7f), new(BishopWall, .76f, .94f) },
        new Beat[] { new(Charge, 1.06f, .88f), new(Flank, .82f, .64f), new(Charge, .98f, 1.18f) },
        new Beat[] { new(Gate, .96f, .81f), new(Chase, 1.02f, .86f), new(Fan, .88f, 1.12f), new(ReturnRook, .98f, 1.28f) },
        new Beat[] { new(Trap, .97f, .8f), new(Fork, .87f, .71f), new(Flank, .76f, 1.04f), new(Footprints, 1, 1.3f) },
        new Beat[] { new(Fan, .91f, .7f), new(Pair, .82f, 1.12f), new(Pressure, 1.08f, 1.4f) },
        new Beat[] { new(Flank, .87f, .6f), new(Charge, 1.02f, .87f), new(Trap, .85f, 1.13f) },
        new Beat[] { new(Snipe, 1.04f, .59f), new(Snipe, 1.04f, .75f), new(RookWall, .84f, 1.12f) },
        new Beat[] { new(Chase, 1.07f, .78f), new(Charge, 1.02f, .77f), new(Chase, 1, 1.21f) }
    };

    readonly Beat[][] boardChains =
    {
        new Beat[] { new(Check, .85f, 1.09f), new(Invert, .76f, 1.05f), new(March, 1.18f, 1.5f) },
        new Beat[] { new(Chase, 1.05f, .64f), new(Chase, 1, .62f), new(Chase, .96f, 1.1f), new(Smash, 1.1f, 1.32f) },
        new Beat[] { new(Files, .82f, 1.06f), new(Ranks, .8f, 1.05f), new(Gate, .87f, 1.18f), new(March, 1.18f, 1.5f) },
        new Beat[] { new(Large, .96f, 1.08f), new(Charge, 1.03f, .91f), new(Lattice, .91f, 1.18f) },
        new Beat[] { new(Pincer, .92f, 1.14f), new(Smash, 1.1f, 1.32f), new(Flank, .78f, 1.07f) },
        new Beat[] { new(Snipe, 1.08f, .62f), new(Snipe, 1.08f, 1.07f), new(Check, .93f, 1.16f), new(Invert, .83f, 1.1f) }
    };

    readonly CombatEffects effects;
    readonly CombatAudio sound;
    readonly Transform root;
    readonly Material red, ivory;
    readonly Mesh knightShape, pawnRow;
    public readonly DodgeBoard Board;
    readonly DodgeTrail trail;
    readonly List<(PracticePiece.Kind kind, Transform body)> models = new();
    // 가장 짧은 발사 간격 두 번보다 긴 공격까지 겹칠 수 있다.
    readonly DodgeVolley[] volleys = { new(), new(), new() };
    readonly int[] runsAfter; // 각 공격 묶음 직후에 이어질 왕관 칸의 수
    int chain, beat, slot;
    int runsLeft, runIndex;
    float untilNext, elapsed, grace;
    DodgeVolley pawnRowWarning;
    const string RecordKey = "Training.Dodge.BestScore";
    int recordAtStart;
    Vector3 previous, velocity;
    bool tracking, transpose;

    public float Yaw { get; set; }
    public int Streak { get; private set; }
    public int Lives { get; private set; } = MaxLives;
    public int Score { get; private set; }
    public int BestStreak { get; private set; }
    public int BestScore => Max(recordAtStart, Score);
    public bool NewRecord => Score > recordAtStart;
    public float Countdown { get; private set; }
    public float FallTime { get; private set; }
    public bool Warning => Board.Warning || pawnRowWarning is { PawnWarning: true };
    public bool Jumpable => Board.Warning ? Board.Jumpable : pawnRowWarning is { PawnWarning: true };
    public bool PressureWarning => pawnRowWarning is { PressureWarning: true };
    public float Remaining => Board.Warning ? Board.Remaining : pawnRowWarning?.Remaining ?? 0;
    public float Tremor => Board.Tremor;

    public DodgeDrill(BossContext context, Mesh knightShape)
    {
        effects = context.Effects;
        sound = context.Sound;
        this.knightShape = knightShape;
        root = Forge.Group(context.Root, "Dodge drill", Vector3.zero);
        red = ChessWood.Material("CA4030");
        ivory = ChessWood.Material("FFE0A0");
        Board = new DodgeBoard(root, ivory, effects, sound);
        trail = new DodgeTrail(root, red, effects, sound);
        runsAfter = new int[pieceChains.Length + boardChains.Length];
        recordAtStart = PlayerPrefs.GetInt(RecordKey);
        pawnRow = MakeRow();
        effects.ReserveWarnings(6);
    }

    // 판 너비만큼 늘어선 폰 54개를 색별로 합쳐 대열 하나를 두 번에 그린다.
    static Mesh MakeRow()
    {
        var pawn = ChessWood.Turn("pawn", 16);
        var row = new Mesh { name = "Pawn line" };
        var parts = new CombineInstance[27];
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i].mesh = pawn;
            parts[i].transform = Matrix4x4.TRS(Vector3.right * ((i - 13) * 1.76f),
                Quaternion.identity, Vector3.one * .78f);
        }
        row.CombineMeshes(parts);
        row.UploadMeshData(true);
        Object.Destroy(pawn);
        return row;
    }

    Transform Take(PracticePiece.Kind kind)
    {
        foreach (var model in models)
            if (model.kind == kind && !model.body.gameObject.activeSelf) return model.body;

        Transform piece;
        if (kind == Pawn)
        {
            piece = Forge.Group(root, "Pawn rank", Vector3.zero);
            ChessWood.Mount(piece, "pawn", 1, ivory, pawnRow).localPosition = Vector3.left * .44f;
            ChessWood.Mount(piece, "pawn", 1, red, pawnRow).localPosition = Vector3.right * .44f;
        }
        else piece = kind switch
        {
            Knight => ChessWood.Mount(root, "knight", 4.35f, red, knightShape),
            Rook => ChessWood.Make(root, "rook", 5.2f, red, 40),
            Queen => ChessWood.Make(root, "queen", 5.65f, ivory, 40),
            _ => ChessWood.Make(root, "bishop", 5, ivory, 40)
        };
        models.Add((kind, piece));
        return piece;
    }

    void ClearAttacks()
    {
        foreach (var volley in volleys) volley.Reset();
        pawnRowWarning = null;
        trail.Reset();
        Board.Reset();
        effects.ClearWarnings();
    }

    void SaveRecord()
    {
        if (!NewRecord || PlayerPrefs.GetInt(RecordKey) >= Score) return;
        PlayerPrefs.SetInt(RecordKey, Score);
        PlayerPrefs.Save();
    }

    public void ResetWave(bool starting)
    {
        SaveRecord();
        ClearAttacks();
        recordAtStart = BestScore;
        Lives = MaxLives;
        elapsed = grace = FallTime = untilNext = 0;
        Countdown = starting ? 3 : 0;
        chain = beat = slot = Streak = BestStreak = Score = 0;
        runsLeft = runIndex = 0;
        if (starting) PlanRound(true);
        velocity = Vector3.zero;
        tracking = false;
    }

    /// <summary>기물 두 묶음마다 광역기를 한 묶음 섞고, 연속 왕관 앞뒤에는 이동 부담을 줄인다.</summary>
    void PlanRound(bool first)
    {
        Shuffle(pieceChains);
        Shuffle(boardChains);
        // 첫 세 번 안에 한 번은 조준이 따라오다가 고정되는 순간을 연습하게 한다.
        if (first)
        {
            int opening = System.Array.FindIndex(pieceChains, group => System.Array.Exists(group, cue => Tracks(cue.attack)));
            (pieceChains[0], pieceChains[opening]) = (pieceChains[opening], pieceChains[0]);
        }

        System.Array.Clear(runsAfter, 0, runsAfter.Length);
        int relay = Random.Range(1, boardChains.Length - 1);
        for (int i = 0; i < boardChains.Length; i++)
        {
            if (i == relay - 1 && i != 0) continue;
            int after = i * 3 + Random.Range(1, 3);
            runsAfter[after] = i == relay ? (first ? 2 : 3) : 1;
        }

        void Shuffle(Beat[][] group)
        {
            for (int i = 0; i < group.Length - 1; i++)
            {
                // 직전 바퀴의 첫 묶음과 마지막 묶음은 다음 첫 순서에서 제외한다.
                int j = i == 0 && !first ? Random.Range(1, group.Length - 1) : Random.Range(i, group.Length);
                (group[i], group[j]) = (group[j], group[i]);
            }
        }
    }

    public int Tick(float dt, Vector3 player, bool evading)
    {
        if (Lives == 0)
        {
            if (FallTime < DuelCamera.Landing && FallTime + dt >= DuelCamera.Landing) sound.Play("step", .5f);
            FallTime += dt;
            return 0;
        }

        // 숫자를 세는 동안에는 공격 순서와 난이도, 이동 예측을 진행하지 않는다.
        if (Countdown > 0)
        {
            int second = CeilToInt(Countdown);
            Countdown = Max(0, Countdown - dt);
            if (Countdown == 0) sound.Play("start", .65f);
            else if (CeilToInt(Countdown) != second) sound.Play("select", .7f);
            return 0;
        }

        elapsed += dt;
        grace = Max(0, grace - dt);
        float pace = Clamp01(elapsed / 105);
        effects.ClearWarnings();
        if (!tracking) previous = player;
        tracking = true;
        // 대시 속도까지 외삽해 예고가 벽으로 날아가지 않도록 평상시 이동 속도까지만 읽는다.
        Vector3 step = player - previous;
        step.y = 0;
        velocity = Vector3.Lerp(velocity, Vector3.ClampMagnitude(step / dt, PlayerMotor.MoveSpeed), 1 - Exp(-13 * dt));
        untilNext -= dt;
        // 충격파 도달과 이동 칸 이탈은 플레이어 경로에 따라 종료 시점이 달라진다.
        if (Board.BlocksNext) untilNext = Max(untilNext, .2f);
        if (untilNext <= 0 && runsLeft > 0)
        {
            untilNext += Board.BeginRefuge(player, Yaw, runIndex++, .72f * (1 - pace)) + .32f;
            runsLeft--;
        }
        else if (untilNext <= 0)
        {
            var sequence = chain % 3 == 2 ? boardChains[chain / 3] : pieceChains[chain - chain / 3];
            if (beat == 0) transpose = Random.value < .5f;
            Beat cue = sequence[beat];
            float warning = cue.warning * Lerp(1.58f, .96f, pace);
            float interval = cue.interval * Lerp(2.05f, .96f, pace);
            float actual = Begin(cue.attack, new Vector3(player.x, 0, player.z), warning, Lerp(.58f, 1.08f, pace));
            untilNext += interval + (actual - warning);
            if (++beat == sequence.Length)
            {
                beat = 0;
                runsLeft = runsAfter[chain];
                // 마지막 기물이 목표점을 지나 판정을 마친 뒤에 왕관을 띄운다.
                if (runsLeft > 0 && cue.attack < Check)
                    untilNext += Max(0, warning + DodgeVolley.Tail - interval);
                if (++chain == runsAfter.Length)
                {
                    chain = 0;
                    PlanRound(false);
                }
            }
        }

        int hit = Resolve(Board.Tick(dt, player, velocity, evading));
        hit |= Resolve(trail.Tick(dt, player, evading));
        foreach (var volley in volleys)
            hit |= Resolve(volley.Tick(dt, previous, player, velocity, evading, effects, sound));
        previous = player;
        return hit;
    }

    int Resolve(DodgeResult result)
    {
        if (result == DodgeResult.None || Lives == 0) return 0;
        if (result == DodgeResult.Hit)
        {
            if (grace > 0) return 0;
            grace = .7f;
            Streak = 0;
            if (--Lives == 0)
            {
                ClearAttacks();
                SaveRecord();
                sound.Play("defeat", .56f);
            }
            return 1;
        }
        Score += 100 + Min(10, Streak) * 10;
        Streak++;
        BestStreak = Max(Streak, BestStreak);
        sound.Play("select", .42f);
        return 0;
    }

    /// <summary>기물의 출발점과 대형을 정하고 추적 공격의 조준은 각 기물에 맡긴다.</summary>
    float Begin(Attack attack, Vector3 player, float warning, float speed)
    {
        Vector3 look = Quaternion.Euler(0, Yaw, 0) * Vector3.forward;
        bool horizontal = Abs(look.x) > Abs(look.z);
        Vector3 front = horizontal ? Vector3.right : Vector3.forward;
        Vector3 side = horizontal ? Vector3.forward : Vector3.right;
        Vector3 ahead = Court.ClampPlayer(player + velocity * (Min(.9f, warning) * .78f));
        float mirror = transpose == (beat % 2 == 0) ? -1 : 1;
        Vector3 diagonal = (front + side * mirror).normalized;
        Vector3 other = (front - side * mirror).normalized;
        sound.Play("windup", .42f);

        if (attack == Footprints) return trail.Begin(player, warning, speed);
        if (attack == March) return Board.BeginMarch(player, Approach(front, player, look), warning, speed);
        if (attack >= Check)
        {
            var shape = attack switch
            {
                Files => transpose ? DodgeBoard.Pattern.Ranks : DodgeBoard.Pattern.Files,
                Ranks => transpose ? DodgeBoard.Pattern.Files : DodgeBoard.Pattern.Ranks,
                Lattice => DodgeBoard.Pattern.Grid,
                Large => DodgeBoard.Pattern.Large,
                Smash => DodgeBoard.Pattern.Smash,
                _ => DodgeBoard.Pattern.Check
            };
            return Board.Begin(shape, player, Approach(front, player, look), warning, attack == Invert);
        }

        var volley = volleys[slot];
        slot = (slot + 1) % volleys.Length;
        volley.Begin(warning, speed, Tracks(attack));
        void Line(PracticePiece.Kind kind, Vector3 at, Vector3 axis)
        {
            if (kind == Pawn) at = axis * Vector3.Dot(at, axis);
            volley.Add(Take(kind), kind, at, Approach(axis, at, look));
        }
        void Jump(Vector3 at)
        {
            Vector3 from = Approach(front, at, look) * 12 + Approach(side, at, look) * 6;
            volley.Add(Take(Knight), Knight, at, from);
        }

        switch (attack)
        {
            case ReturnRook:
                Line(Rook, player, front);
                return volley.ReturnRook();
            case Pressure:
                pawnRowWarning = volley;
                Line(Pawn, player, front);
                Line(Rook, player, side);
                break;
            case Cross:
                Line(Rook, player, front);
                Line(Rook, player, side);
                break;
            case Scissors:
                Line(Bishop, ahead, diagonal);
                Line(Bishop, ahead, other);
                break;
            case RookWall:
            case BishopWall:
                bool straight = attack == RookWall;
                var axis = straight ? front : diagonal;
                Vector3 spacing = Vector3.Cross(Vector3.up, axis) * (straight ? 6 : 5.4f);
                for (int i = -1; i <= 1; i++)
                {
                    Vector3 point = ahead + spacing * i;
                    if (Court.ClampPlayer(point) == point) Line(straight ? Rook : Bishop, point, axis);
                }
                break;
            case Chase:
                Jump(player);
                break;
            case Fork:
                Jump(player);
                Vector3 spread = (velocity.sqrMagnitude > 4 ? velocity.normalized : side) * 6.6f;
                for (int i = -1; i <= 1; i += 2)
                {
                    Vector3 point = player + spread * i;
                    if (Court.ClampPlayer(point) == point) Jump(point);
                }
                break;
            case PawnRank:
            case PawnFile:
                pawnRowWarning = volley;
                Line(Pawn, player, (attack == PawnRank) != transpose ? front : side);
                break;
            case Charge:
                Line(Queen, player, look);
                break;
            case Snipe:
                Line(Bishop, player, Quaternion.Euler(0, mirror * 43, 0) * look);
                break;
            case Flank:
                Line(Queen, player, Quaternion.Euler(0, mirror * 54, 0) * look);
                break;
            case Fan:
                for (int i = -1; i <= 1; i++)
                    Line(Bishop, player, Quaternion.Euler(0, i * 36, 0) * look);
                break;
            case Gate:
                // 룩 세 개가 한 곳만 비워 둔 채 전진한다. 비는 쪽이 판 밖이면 대열을 뒤집는다.
                Vector3 gap = side * (mirror * 4.5f);
                if (Court.ClampPlayer(player + gap) != player + gap) gap = -gap;
                Line(Rook, player, front);
                if (Court.ClampPlayer(player - gap) == player - gap) Line(Rook, player - gap, front);
                if (Court.ClampPlayer(player + 2 * gap) == player + 2 * gap) Line(Rook, player + 2 * gap, front);
                break;
            case Pair:
                Vector3 offset = side * 2.55f;
                Jump(Court.ClampPlayer(player - offset));
                Jump(Court.ClampPlayer(player + offset));
                break;
            case Trap:
                Line(Rook, player, front);
                Jump(Court.ClampPlayer(player + side * (mirror * 4.4f)));
                break;
            case Pincer:
                Line(Rook, ahead, front);
                Line(Bishop, player, diagonal);
                Jump(ahead);
                break;
        }
        return warning;
    }

    static Vector3 Approach(Vector3 axis, Vector3 point, Vector3 look)
    {
        // 우선 시야 앞쪽에서 출발하되 벽과 가까우면 긴 쪽 진입로를 사용한다.
        if (Vector3.Dot(axis, look) < 0) axis = -axis;
        Vector3 start = point + axis * 14;
        if (Court.ClampPlayer(start) == start) return axis;
        Vector3 opposite = point - axis * 14;
        return (opposite - Court.ClampPlayer(opposite)).sqrMagnitude < (start - Court.ClampPlayer(start)).sqrMagnitude
            ? -axis : axis;
    }

    public void Dispose()
    {
        SaveRecord();
        Board.Dispose();
        if (root) Object.Destroy(root.gameObject);
        Object.Destroy(pawnRow);
        Object.Destroy(red);
        Object.Destroy(ivory);
    }
}
