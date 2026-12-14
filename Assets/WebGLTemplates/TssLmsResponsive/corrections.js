(function (root) {
  "use strict";
  const api = root.TssScorm.correction;
  const view = { phase: "initial", message: "", busy: false, canSave: false };
  const idPattern = /^[a-f0-9]{32}$/;
  let db, loadedRun, checkpoint;

  function storage(key, mode, value) {
    return new Promise((resolve, reject) => {
      const begin = () => {
        const transaction = db.transaction("attempts", mode);
        const store = transaction.objectStore("attempts");
        const request = mode === "readonly" ? store.get(key) : value ? store.put(value, key) : store.delete(key);
        transaction.oncomplete = () => resolve(request.result);
        transaction.onabort = () => reject(transaction.error || Error("Browser storage transaction interrupted."));
      };
      if (db) { begin(); return; }
      const open = root.indexedDB.open("TssCorrectionSessions", 1);
      open.onupgradeneeded = () => open.result.createObjectStore("attempts");
      open.onerror = () => reject(open.error);
      open.onblocked = () => reject(Error("Close other TSS browser windows and retry."));
      open.onsuccess = () => {
        db = open.result;
        db.onversionchange = () => { db.close(); db = null; };
        try { begin(); } catch (error) { reject(error); }
      };
    });
  }

  function scope(run) {
    const learner = api.context().state.learnerId;
    if (!idPattern.test(run) || !learner) throw Error("Moodle did not provide a valid attempt identity.");
    return JSON.stringify([root.location.pathname, learner, run]);
  }

  function operate(operation) {
    if (view.busy) return false;
    view.busy = true;
    view.error = false;
    view.message = "";
    Promise.resolve().then(operation).catch(error => {
      view.error = true;
      view.message = error.message || "The attempt could not be saved. Please retry.";
    }).finally(() => { view.busy = false; });
    return true;
  }

  function metadata() {
    const value = api.context().metadata;
    return value && value.version === 2 ? value : null;
  }

  function initialReport() {
    return checkpoint?.initialReport ||
      (checkpoint?.report?.attemptId === metadata()?.initialId ? checkpoint?.report : null);
  }

  function getState() {
    const current = api.context(), marker = metadata();
    const archiveState = root.TssAttemptArchive && root.TssAttemptArchive.getState(current.state.learnerId);
    view.available = !!marker || !!(archiveState && archiveState.mode !== "disabled" && current.state.mode !== "local");
    view.canSave = view.available && !current.finished && current.state.mode === "connected" && !(marker && (marker.finalized || marker.stage));
    view.readOnly = current.state.mode === "review" || current.state.mode === "submitted" && !marker || current.finished && !marker;
    if (marker) {
      view.phase = marker.finalized ? "done" : marker.stage || (marker.initialId ? "correction" : "initial");
      view.pending = !!marker.stage;
      view.officialGrade = marker.officialGrade;
      view.correctionGrade = marker.correctionGrade;
      view.progression = !!marker.progression;
      if (loadedRun !== marker.run && !view.busy && current.state.mode !== "review") {
        loadedRun = marker.run;
        operate(async () => {
          if (marker.finalized) await storage(scope(marker.run), "readwrite", null);
          else {
            checkpoint = await storage(scope(marker.run), "readonly");
            if (!checkpoint || !checkpoint.json) throw Error("The checkpoint is missing from this browser profile.");
          }
        });
      }
    }
    view.hasCheckpoint = !!(marker && !marker.finalized && checkpoint && checkpoint.json && !current.finished);
    view.blocked = !!(marker && !marker.finalized && !view.hasCheckpoint);
    return view;
  }

  async function save(json) {
    const saved = JSON.parse(json);
    const prior = metadata();
    if (!getState().canSave || (prior && prior.run !== saved.run)) throw Error("Resume the matching open Moodle attempt before saving.");
    const key = scope(saved.run);
    const next = { json: json, initialReport: initialReport() };
    await storage(key, "readwrite", next);
    const marker = prior || { app: "tss-scorm", version: 2, run: saved.run, scenario: saved.scenario };
    api.commit(marker);
    checkpoint = next;
    loadedRun = marker.run;
    return marker;
  }

  async function archive(report, key) {
    const adapter = root.TssAttemptArchive, lms = api.context().state;
    const state = adapter && adapter.getState(lms.learnerId);
    if (!state || state.mode === "disabled" || state.mode === "unavailable") throw Error("The attempt archive is unavailable for this Moodle activity.");
    const pending = await storage(key, "readonly");
    adapter.submit(report, { ...lms, mode: "submitted", submittedAttemptId: report.attemptId }, {
      wasPosted: !!pending.archivePosted,
      beforePost: () => storage(key, "readwrite", { ...pending, archivePosted: true })
    });
    for (let i = 0; i < 120; i++) {
      const status = adapter.getState(lms.learnerId);
      if (status.mode === "saved" && status.attemptId === report.attemptId) return;
      if (status.mode !== "saving") throw Error(status.message || "The archive did not confirm the submission.");
      await new Promise(resolve => root.setTimeout(resolve, 500));
    }
    throw Error("Waiting for the attempt archive timed out. Please retry.");
  }

  async function submit(stage, json, snapshot) {
    let marker = metadata();
    const lms = api.context().state;
    if (lms.mode !== "connected" || (marker && marker.finalized)) throw Error("A writable Moodle attempt is required.");
    const adapter = root.TssAttemptArchive && root.TssAttemptArchive.getState(lms.learnerId);
    if (!adapter || ["disabled", "unavailable"].includes(adapter.mode)) throw Error("The attempt archive is unavailable for this Moodle activity.");
    let report;
    if (marker && marker.stage) {
      if (marker.stage !== stage) throw Error("Retry the pending submission first.");
      const pending = await storage(scope(marker.run), "readonly");
      report = pending && pending.report;
      if (!report || report.attemptId !== marker.stageId) throw Error("The pending submission is missing from this browser.");
    } else {
      if (stage !== (marker && marker.initialId ? "final" : "initial")) throw Error("This submission is out of order.");
      report = JSON.parse(json);
      const qualifies = api.validate(report);
      report.progression = !!(marker && marker.progression) || qualifies;
      if (stage !== report.submissionStage || JSON.parse(snapshot).run !== report.sessionId) throw Error("The submission does not match the gameplay session.");
      marker = marker || await save(snapshot);
      if (marker.run !== report.sessionId) throw Error("The submission belongs to a different Moodle attempt.");
      const index = stage === "initial" ? api.interactionCount() : 0;
      if (!Number.isSafeInteger(index) || index < 0 || index > 1000000) throw Error("Invalid Moodle interaction index.");
      const pending = { json: snapshot, report: report, initialReport: initialReport() };
      await storage(scope(marker.run), "readwrite", pending);
      marker = { ...marker, stage: stage, stageId: report.attemptId, baseIndex: index, stageCommitted: false };
      api.commit(marker);
      checkpoint = pending;
    }
    if (!marker.stageCommitted && stage === "initial") {
      const progressed = !!(marker.progression || report.progression);
      api.writeInitial(report, marker.baseIndex);
      marker = { ...marker, stageCommitted: true, progression: progressed };
      api.commit(marker, progressed ? "passed" : "incomplete");
    }
    await archive(report, scope(marker.run));
    const final = stage === "final";
    const next = {
      app: "tss-scorm", version: 2, run: marker.run, scenario: marker.scenario,
      initialId: final ? marker.initialId : report.attemptId,
      officialGrade: final ? marker.officialGrade : (report.hasScore ? report.score : null),
      progression: !!(marker.progression || report.progression), finalized: final
    };
    if (final) next.correctionGrade = report.hasScore ? report.score : null;
    api.commit(next, final ? (next.progression ? "passed" : "failed") : null);
    if (final) {
      checkpoint = null;
      // The finalized LMS marker doubles as the cleanup receipt if the tab closes before deletion.
      root.TssScorm.finish();
      await storage(scope(marker.run), "readwrite", null);
    } else {
      checkpoint = { json: checkpoint.json, initialReport: report };
      await storage(scope(marker.run), "readwrite", checkpoint);
    }
  }

  root.TssCorrections = {
    getState,
    read: () => getState().hasCheckpoint ? checkpoint.json : "",
    initialReport: () => JSON.stringify(initialReport() || null),
    save: (json, manual) => operate(async () => {
      await save(json);
      view.message = manual ? "Saved. You can close this window." : "";
    }),
    submit: (stage, report, snapshot) => operate(() => submit(stage, report, snapshot)),
    close: () => { root.TssScorm.finish(); if (root.opener) root.close(); }
  };
})(window);
