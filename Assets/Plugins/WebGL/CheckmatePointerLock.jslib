mergeInto(LibraryManager.library, {
    $CheckmateFirstMove: function (event) {
        if (document.pointerLockElement !== Module['canvas'] || !(event.movementX || event.movementY)) return;
        window.removeEventListener('mousemove', CheckmateFirstMove, { capture: true });

        // Chrome은 잠금 몇 프레임 뒤에 커서를 창 중앙으로 옮긴 거리까지 첫 입력으로 보낼 수 있다.
        // 잠긴 좌표와 이동량의 합이 중앙에 닿는 경우만 제외한다. 화면 배율에 따른 반올림을 허용한다.
        var dx = window.innerWidth / 2 - event.clientX;
        var dy = window.innerHeight / 2 - event.clientY;
        if (Math.abs(dx) <= 2 && Math.abs(dy) <= 2) return;
        if (Math.abs(dx - event.movementX) <= 2 && Math.abs(dy - event.movementY) <= 2)
            event.stopImmediatePropagation();
    },

    Checkmate_HasPointerLock__deps: ['$CheckmateFirstMove'],
    Checkmate_HasPointerLock: function () {
        var locked = document.pointerLockElement === Module['canvas'] && document.hasFocus();
        // 잠금이 풀린 동안 같은 리스너를 등록해도 한 번만 호출된다.
        if (!locked) window.addEventListener('mousemove', CheckmateFirstMove, { capture: true });
        return locked;
    }
});
