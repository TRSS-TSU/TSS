(function () {
  "use strict";
  const attempts = new Map();
  const ready = { mode: "connected", message: "Save this attempt to the demo archive." };

  window.TssDemoArchive = {
    state: id => attempts.get(id)?.state || ready,
    async submit(id, report) {
      let attempt = attempts.get(id);
      if (attempt?.state.mode === "saving" || attempt?.state.mode === "submitted") return;
      if (!attempt) {
        attempt = { report };
        attempts.set(id, attempt);
      }
      attempt.state = { mode: "saving", message: "Saving attempt…" };
      const controller = new AbortController();
      const timeout = setTimeout(() => controller.abort(), 20000);
      try {
        const response = await fetch(window.TssDemoEndpoint, {
          method: "POST",
          credentials: "include",
          headers: { "Content-Type": "text/plain;charset=UTF-8" },
          body: attempt.report,
          signal: controller.signal
        });
        if (!response.ok) throw Error(response.status);
        const receipt = await response.json();
        if (receipt.attemptId !== id) throw Error("Invalid save receipt");
        attempt.state = { mode: "submitted", message: "Attempt saved to the demo archive." };
      } catch (_) {
        attempt.state = { mode: "error", message: "Save failed. Keep this tab open and retry." };
      } finally {
        clearTimeout(timeout);
      }
    }
  };
})();
