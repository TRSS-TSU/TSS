(() => {
  const url = new URL("binder.html", document.baseURI).href;
  let popup = null;
  let latest = null;
  let ready = false;
  const origin = location.origin;
  window.TssBinder = {
    open() {
      if (popup && !popup.closed) { popup.focus(); return true; }
      ready = false;
      popup = window.open(url, "TSSScenarioBinder");
      if (!popup) { console.warn("[TSS Binder] Popup blocked; allow popups for this site and click Binder again."); return false; }
      return true;
    },
    update(json) { latest = json; if (ready && popup && !popup.closed) popup.postMessage(json, origin); }
  };
  window.addEventListener("message", event => {
    if (event.origin !== origin || event.source !== popup || event.data?.type !== "TSS_BINDER_READY") return;
    ready = true;
    if (latest) popup.postMessage(latest, origin);
  });
})();
