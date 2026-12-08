/* Independent attempt archive transport. No credentials are embedded in the package. */
(function (root) {
  "use strict";
  var config = root.TssArchiveConfig || {}, pending = null, busy = false, savedLms = false;
  var state = { mode: config.enabled ? "ready" : "disabled", message: "", attemptId: "" };
  function key(learnerId) { return "tss-archive:" + config.environment + ":" + learnerId + ":" + root.location.pathname; }
  function remember() { try { root.sessionStorage.setItem(key(pending.learnerId), JSON.stringify(pending)); } catch (_) {} }
  function restore(learnerId) {
    if (!config.enabled || pending) return;
    try {
      var saved = JSON.parse(root.sessionStorage.getItem(key(learnerId)) || "null");
      if (saved && saved.learnerId === learnerId && saved.environment === config.environment && saved.report && /^[a-f0-9]{32}$/.test(saved.report.attemptId)) {
        pending = saved; state.mode = "error"; state.attemptId = saved.report.attemptId;
        state.message = "Attempt archive: saved upload needs retrying.";
      }
    } catch (_) {}
  }
  function send() {
    if (busy || !pending) return;
    busy = true; state.mode = "saving"; state.message = "Attempt archive: saving…";
    var payload = pending, controller = new AbortController();
    var timer = root.setTimeout(function () { controller.abort(); }, 20000);
    root.fetch(config.endpoint, { method: "POST", headers: { "Content-Type": "application/json" }, credentials: "omit", body: JSON.stringify(payload), signal: controller.signal })
      .then(function (response) { if (!response.ok) throw Error("HTTP " + response.status); return response.json(); })
      .then(function (receipt) {
        if (!receipt.saved || receipt.attemptId !== payload.report.attemptId) throw Error("Invalid save receipt");
        state.mode = "saved"; state.message = "Attempt archive: saved.";
        savedLms = payload.lmsSubmitted;
        try { root.sessionStorage.removeItem(key(payload.learnerId)); } catch (_) {}
        pending = null;
      }).catch(function () { state.mode = "error"; state.message = "Attempt archive: upload failed. Your results are retained in this tab; click Retry submission."; })
      .finally(function () { root.clearTimeout(timer); busy = false; });
  }
  function submit(report, lms) {
    if (!config.enabled || busy || !report || !lms.learnerId || ["local", "review", "invalid"].includes(lms.mode)) return;
    restore(lms.learnerId);
    // Always retry the original frozen payload before accepting a different attempt.
    if (pending && pending.report.attemptId !== report.attemptId) { state.mode = "error"; state.message = "Attempt archive: retry the previous attempt before uploading another."; return; }
    if (state.mode === "saved" && state.attemptId === report.attemptId && !pending && (savedLms || lms.submittedAttemptId !== report.attemptId)) return;
    if (!pending) pending = { schemaVersion: 1, environment: config.environment, learnerId: lms.learnerId, learnerName: lms.learnerName || "", submittedAt: new Date().toISOString(), lmsSubmitted: false, report: JSON.parse(JSON.stringify(report)) };
    pending.lmsSubmitted = pending.lmsSubmitted || lms.submittedAttemptId === report.attemptId;
    state.attemptId = pending.report.attemptId; remember(); send();
  }
  root.TssAttemptArchive = { submit: submit, getState: function (learnerId) { restore(learnerId); return state; }, retry: function (lms) { restore(lms.learnerId); if (pending) { pending.lmsSubmitted = pending.lmsSubmitted || lms.submittedAttemptId === pending.report.attemptId; remember(); send(); } return state; } };
})(window);
