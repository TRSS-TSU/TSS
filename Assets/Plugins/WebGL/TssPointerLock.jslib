mergeInto(LibraryManager.library, {
  $TssPointerLock: {
    canvas: null,
    allowed: false,
    held: false,
    warned: false,
    active: function () {
      return document.pointerLockElement === TssPointerLock.canvas;
    },
    release: function () {
      TssPointerLock.held = false;
      if (TssPointerLock.active()) document.exitPointerLock();
    },
    error: function () {
      TssPointerLock.release();
      if (TssPointerLock.warned) return;
      TssPointerLock.warned = true;
      var message = "Mouse capture was denied. Release and press the right mouse button to retry. If embedded in Moodle/SCORM, the host must permit pointer lock (sandbox: allow-pointer-lock), or open the activity in a new window.";
      console.warn(message);
      TssPointerLock.canvas.dispatchEvent(new CustomEvent("tss-pointer-lock-error", { detail: message }));
    },
    init: function () {
      if (TssPointerLock.canvas) return;
      var canvas = TssPointerLock.canvas = Module.canvas;
      canvas.addEventListener("contextmenu", function (event) { event.preventDefault(); });
      canvas.addEventListener("mousedown", function (event) {
        if (event.button !== 2 || !TssPointerLock.allowed || document.hidden) return;
        TssPointerLock.held = true;
        canvas.focus();
        // This call must stay inside the browser's user-activation event.
        try {
          if (!canvas.requestPointerLock) { TssPointerLock.error(); return; }
          var request = canvas.requestPointerLock();
          if (request && request.catch) request.catch(TssPointerLock.error);
        } catch (error) { TssPointerLock.error(); }
      }, true);
      document.addEventListener("mouseup", function (event) {
        if (event.button === 2) TssPointerLock.release();
      }, true);
      document.addEventListener("mousemove", function (event) {
        if (TssPointerLock.held && !(event.buttons & 2)) TssPointerLock.release();
      }, true);
      document.addEventListener("keydown", function (event) {
        if (event.key === "Escape") TssPointerLock.release();
      }, true);
      document.addEventListener("pointerlockchange", function () {
        if (!TssPointerLock.active()) TssPointerLock.held = false;
        // A pending request may succeed after RMB release, UI opening or blur.
        else if (!TssPointerLock.held || !TssPointerLock.allowed || document.hidden)
          TssPointerLock.release();
      });
      document.addEventListener("pointerlockerror", TssPointerLock.error);
      window.addEventListener("blur", TssPointerLock.release);
      window.addEventListener("pagehide", TssPointerLock.release);
      document.addEventListener("visibilitychange", function () {
        if (document.hidden) TssPointerLock.release();
      });
    }
  },
  TssPointerLock_Init__deps: ["$TssPointerLock"],
  TssPointerLock_Init: function () { TssPointerLock.init(); },
  TssPointerLock_SetAllowed__deps: ["$TssPointerLock"],
  TssPointerLock_SetAllowed: function (allowed) {
    TssPointerLock.allowed = !!allowed;
    if (!allowed) TssPointerLock.release();
  },
  TssPointerLock_IsActive__deps: ["$TssPointerLock"],
  TssPointerLock_IsActive: function () {
    return TssPointerLock.held && TssPointerLock.active();
  },
  TssPointerLock_Release__deps: ["$TssPointerLock"],
  TssPointerLock_Release: function () { TssPointerLock.release(); }
});
