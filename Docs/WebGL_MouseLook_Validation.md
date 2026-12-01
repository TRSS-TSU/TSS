# WebGL mouse-look validation — December 1, 2026

Implemented right-button browser Pointer Lock for the training and room cameras. Capture ends on button release, Escape, focus/visibility loss, browser unlock, UI activation, controller disable, and scene changes. Capture resumes only after a fresh right-button press. Canvas context menus are suppressed. Editor input remains on its existing path.

## Files in the proposed commit

| File | Change |
| --- | --- |
| `Assets/used_imported_assets/Starter Assets/WebGLMouseLook.cs` | Shared Web-only capture state and release API; disables sticky lock. |
| `Assets/used_imported_assets/Starter Assets/ThirdPersonController.cs` | Browser capture gates mouse rotation; preserves gamepad and Editor paths. |
| `Assets/used_imported_assets/Starter Assets/FirstPersonController.cs` | Browser capture gates first-person mouse rotation. |
| `Assets/used_imported_assets/Starter Assets/StarterAssetsInputs.cs` | Focus loss clears look input and releases capture; focus return does not capture. |
| `Assets/Scripts/TssMainSceneFirstPerson.cs` | Integrates the current first-person room camera. |
| `Assets/Scripts/TssMenuRoom.cs` | Integrates room look, inspection, disable and teardown. |
| `Assets/Scripts/TssMenuExhibitFloat.cs` | Existing required menu dependency, included with user authorization. |
| `Assets/Scripts/TssMenuRoomSampleBinder.cs` | Existing required menu dependency, included with user authorization. |
| `Assets/Scripts/TssWebGLMouseLookUi.cs` | Connects capture eligibility to gameplay UI and UI hover. |
| `Assets/Scripts/TssRuntimeUi.cs` | Releases capture for menus and prevents restoring an old browser lock. Only these changes are included; existing checklist edits are excluded. |
| `Assets/Plugins/WebGL/TssPointerLock.jslib` | Direct browser-event capture, release, error handling and context-menu suppression. |
| `Assets/WebGLTemplates/TssLmsResponsive/index.html` | Displays capture-denied hosting guidance. |
| `Tools/Tests/webgl-pointer-lock.test.cjs` | Browser-event regression suite using Node's built-in test runner. |
| `Docs/WebGL_MouseLook.md` | Behavior, Moodle/SCORM requirements and manual validation steps. |
| `Docs/WebGL_MouseLook_Validation.md` | This validation record. |

Unity metadata for new Assets files and plugin folders is included. Existing scenes, art, build settings and unrelated script changes are excluded.

## Results

- Browser-event suite: **14 passed, 0 failed**. Covers button/menu behavior, Escape, blur, visibility, page exit, browser unlock, missed button-up, cancellation races, synchronous exceptions, rejected Promises and idempotent initialization.
- Unity WebGL player script compilation: **31 assemblies compiled**.
- Exact proposed commit: **Editor and WebGL runtime assemblies compiled successfully**, independently of unrelated local source changes. The snapshot contains HEAD runtime sources plus only the approved additions and changes.
- Edit Mode suite: **157 passed, 83 failed**. Failures are distributed across cable routing (4), device sessions (24), external scenarios (34), Friday switch (1), physical connection panels (2), placement (5), and scenario results (13). No clean baseline run was established; these failures remain unresolved and a full regression pass cannot be claimed.
- Automated live Chrome test: **blocked** by Chrome's crash-handler startup failure. The 14 passing tests exercise browser-event behavior with a simulated DOM; they are not live-browser end-to-end tests.
- Full development WebGL build: **succeeded, 0 errors, 354 warnings**, duration 7 minutes 1 second. Output: `Builds/PointerLockValidation`. The Pointer Lock plugin is present in the generated framework JavaScript. Build warnings remain for review; a warning-free build is not claimed.

Actual Chrome/Edge/Firefox interaction and the customer's Moodle/SCORM framing permissions still need validation. Sandboxed hosts must grant `allow-pointer-lock`; the build cannot override a host restriction. See the manual checklist in `WebGL_MouseLook.md`.

## Commit and publication

Requested message: `Fix WebGL mouse-look using browser pointer lock`.

Base: `c1843b726ad19f30e4fd855df9faccb0e242fe0b`, branch `main`, remote `https://github.com/TRSS-TSU/TSS.git`. The connected GitHub branch was verified to match the local base.

No commit or push was completed. Local staging failed because `.git/index.lock` could not be created under this session's read-only Git permissions. The connected organization GitHub account also rejected tree creation with HTTP 403, `Resource not accessible by integration`. No remote branch was changed and the local index remains unstaged.

A patch is available at `Docs/Patches/WebGL_MouseLook_Fix.patch`. Its contents are restricted to the reviewed files above, including the scoped `TssRuntimeUi.cs` changes. From a terminal with Git write access, first check that the index has no unrelated staged changes, then run:

```powershell
git apply --cached --check Docs/Patches/WebGL_MouseLook_Fix.patch
git apply --cached Docs/Patches/WebGL_MouseLook_Fix.patch
git diff --cached --stat
git commit -m "Fix WebGL mouse-look using browser pointer lock"
git push origin main
```

The patch stages the reviewed versions without overwriting local working files. It is based on the commit above; review again if HEAD changes before applying it.
