# WebGL right-button mouse look

The room, first-person and third-person cameras use the shared `StarterAssets.WebGLMouseLook` bridge in Web builds. The JavaScript plugin requests Pointer Lock directly during the canvas right-button `mousedown`, so the browser receives a user gesture. Unity continues receiving relative mouse movement outside the canvas bounds. Desktop and Editor input stay unchanged.

Capture ends on right-button release, Escape, window blur, hidden tab, page exit, browser-initiated lock loss, controller disable, scene change or an interactive menu. A fresh right-button press is required to resume. A pending request that succeeds after cancellation is immediately released. Context menus are suppressed only on the game canvas. Unity's sticky Web cursor lock is disabled to keep browser and Unity states aligned.

The runtime UI gate prevents capture while gameplay is blocked or the pointer is over Unity UI. Closing a menu does not restore an old locked cursor state. Equipment inspection keeps cursor access for dragging, zoom and buttons.

## Moodle / SCORM hosting

If the activity or any containing frame has a `sandbox` attribute, its host must include `allow-pointer-lock` in the sandbox permissions. A sandbox restriction from an ancestor frame or HTTP CSP cannot be removed by the Unity build. Preserve the host's other required permissions. If the LMS cannot permit capture, launch the activity in a separate window. `allowfullscreen` alone does not grant pointer lock.

The responsive template shows a warning if capture fails; the cursor remains usable and a fresh right click can retry. Test both embedded and separate-window launches in the customer's actual Moodle configuration.

## Validation

Run the browser-event regression suite with:

```powershell
node --test Tools/Tests/webgl-pointer-lock.test.cjs
```

Rebuild the Web player and serve it over HTTP. Verify in Chrome/Edge and Firefox:

1. Hold RMB and rotate through several full turns, including movement past the original canvas boundary; release to restore the cursor.
2. Press Escape while holding RMB. Movement must stop, with no automatic recapture; release and press RMB again.
3. Alt-tab, hide the tab, or trigger browser unlock while holding RMB. Return and verify that a new press is needed.
4. Open the binder, equipment inspection, CLI/device session, and other menus. Cursor access must remain available; closing the UI must not capture it.
5. Right-click the canvas: no browser context menu. Right-click elsewhere on the page: normal browser behavior.
6. Check a permitted iframe and a sandboxed iframe without `allow-pointer-lock`. The denied case must release capture and show a warning.
7. Check the Editor's existing movement, mouse look, equipment drag and scroll zoom.

References: [Unity WebGLInput.stickyCursorLock](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/webglinput/stickycursorlock), [MDN requestPointerLock](https://developer.mozilla.org/en-US/docs/Web/API/Element/requestPointerLock).
