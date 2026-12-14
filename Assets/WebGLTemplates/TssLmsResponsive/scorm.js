/* Optional SCORM 1.2 transport. Local HTTP hosting requires no LMS or configuration. */
(function (root) {
  "use strict";
  var api = null, initialized = false, finished = false, metadata = null, draft = null;
  var startedAt = Date.now(), archiveReport = null;
  var state = { mode: "local", learnerId: "", learnerName: "", message: "Local testing - LMS reporting unavailable.", submittedAttemptId: "", hasPendingSubmission: false };

  function findApi(start) {
    var current = start;
    for (var i = 0; current && i < 32; i++) {
      try {
        if (current.API && typeof current.API.LMSInitialize === "function") return current.API;
        if (!current.parent || current.parent === current) break;
        current = current.parent;
      } catch (_) { break; }
    }
    return null;
  }
  function fail(message) { state.mode = state.submittedAttemptId ? "submitted" : "error"; state.message = message; return state; }
  function call(name, args) {
    var value = api[name].apply(api, args);
    if (String(value) !== "true") {
      var code = typeof api.LMSGetLastError === "function" ? api.LMSGetLastError() : "unknown";
      throw new Error(name + " failed (LMS error " + code + "). Please retry.");
    }
  }
  function read(name) {
    var value = api.LMSGetValue(name);
    if (typeof api.LMSGetLastError === "function" && String(api.LMSGetLastError()) !== "0") throw new Error("The LMS could not read " + name + ". Please retry.");
    return String(value == null ? "" : value);
  }
  function set(name, value) { call("LMSSetValue", [name, String(value)]); }
  function storageKey() { return "tss-scorm:" + state.learnerId + ":" + root.location.pathname; }
  function saveDraft() { try { root.sessionStorage.setItem(storageKey(), JSON.stringify(draft)); } catch (_) { /* Same-page retry still works when storage is blocked. */ } }
  function clearDraft() { draft = null; state.hasPendingSubmission = false; try { root.sessionStorage.removeItem(storageKey()); } catch (_) {} }
  function sessionTime() {
    var seconds = Math.max(0, Math.min(35999999, Math.floor((Date.now() - startedAt) / 1000)));
    function pad(n) { return String(n).padStart(2, "0"); }
    return pad(Math.floor(seconds / 3600)) + ":" + pad(Math.floor(seconds / 60) % 60) + ":" + pad(seconds % 60);
  }
  function commit() { set("cmi.core.session_time", sessionTime()); call("LMSCommit", [""]); }
  function initialize() {
    if (initialized || finished) return;
    api = findApi(root);
    if (!api) { try { api = findApi(root.opener); } catch (_) {} }
    if (!api) return;
    try {
      call("LMSInitialize", [""]);
      initialized = true;
      state.learnerId = read("cmi.core.student_id");
      state.learnerName = read("cmi.core.student_name");
      var mode = read("cmi.core.lesson_mode"), status = read("cmi.core.lesson_status");
      var credit = read("cmi.core.credit"), saved = read("cmi.suspend_data");
      try { metadata = JSON.parse(saved || "null"); } catch (_) { metadata = null; }
      if (metadata && metadata.app !== "tss-scorm") metadata = null;
      if (mode === "browse" || mode === "review" || credit === "no-credit") {
        state.mode = "review";
        state.message = "LMS preview/review - result submission disabled.";
        return;
      }
      if (metadata && metadata.version === 2 && metadata.run) {
        state.mode = metadata.finalized ? "submitted" : "connected";
        state.submittedAttemptId = metadata.finalized ? metadata.run : "";
        state.message = metadata.finalized ? "This Moodle attempt is finalized." : "Moodle attempt is open.";
        return;
      }
      if ((metadata && metadata.submitted) || /^(completed|passed|failed)$/.test(status)) {
        state.mode = "submitted";
        state.submittedAttemptId = metadata && metadata.attemptId || "previous-lms-attempt";
        state.message = "This LMS attempt is already submitted. Start a new attempt in Moodle to submit again.";
        return;
      }
      state.mode = "connected";
      state.message = "LMS connected. Submit your evaluated results when ready.";
      if (metadata && metadata.pending) {
        try { draft = JSON.parse(root.sessionStorage.getItem(storageKey()) || "null"); } catch (_) {}
        if (draft && draft.report.attemptId === metadata.attemptId && draft.baseIndex === metadata.baseIndex) {
          state.hasPendingSubmission = true;
          state.message = "An earlier submission needs retrying. Retry will send that saved result.";
        } else {
          draft = null;
          fail("An earlier submission is incomplete. Retry its original results or start a new Moodle attempt.");
        }
      }
      if (status === "" || status === "not attempted") { set("cmi.core.lesson_status", "incomplete"); set("cmi.core.exit", "suspend"); commit(); }
    } catch (e) { fail(e.message || "LMS connection failed. Please retry."); }
  }

  function validate(report) {
    if (!report || (report.schemaVersion !== 1 && report.schemaVersion !== 2) || typeof report.attemptId !== "string" || !/^[a-f0-9]{32}$/.test(report.attemptId)) throw new Error("Invalid attempt report.");
    if (!Array.isArray(report.objectives) || report.objectives.length !== 4 || !Array.isArray(report.items) || report.items.length > 10000) throw new Error("Invalid assessment structure.");
    var objectives = new Set(), items = new Set();
    report.objectives.forEach(function (objective) {
      if (!/^WP[1-4]$/.test(objective.id) || objectives.has(objective.id) || typeof objective.isComplete !== "boolean") throw new Error("Invalid work-package objective.");
      objectives.add(objective.id);
    });
    report.items.forEach(function (item) {
      if (typeof item.id !== "string" || !/^[\x21-\x7e]{1,255}$/.test(item.id) || items.has(item.id) || !objectives.has(item.objectiveId) || typeof item.isComplete !== "boolean") throw new Error("Invalid assessment item.");
      items.add(item.id);
    });
    var qualifies = false;
    if (report.hasScore) {
      if (report.schemaVersion !== 2 || !Number.isFinite(report.score) || report.score < 0 || report.score > 100 || report.maximumScore !== 100 || !Number.isFinite(report.passingScore) || report.passingScore < 0 || report.passingScore > 100 || typeof report.passed !== "boolean" || !report.rubricId || !report.rubricVersion || !Array.isArray(report.tasks) || !report.tasks.length || report.tasks.length > 100 || !Array.isArray(report.criticalFailures)) throw new Error("Invalid scored report.");
      var taskIds = new Set(), earned = 0, raw = 0, maximum = 0, critical = [];
      report.tasks.forEach(function (task) {
        if (!/^B4\.[\x21-\x7e]{1,240}$/.test(task.id) || items.has(task.id) || taskIds.has(task.id) || !objectives.has(task.objectiveId) || typeof task.isComplete !== "boolean" || typeof task.critical !== "boolean" || !Number.isFinite(task.pointsEarned) || !Number.isFinite(task.pointsPossible) || task.pointsPossible <= 0 || task.pointsEarned < 0 || task.pointsEarned > task.pointsPossible || !Number.isInteger(task.correctCount) || !Number.isInteger(task.requiredCount) || task.requiredCount <= 0 || task.correctCount < 0 || task.correctCount > task.requiredCount || task.isComplete !== (task.correctCount === task.requiredCount) || !["completed_correct","completed_incorrect","partially_completed_incorrect","not_attempted"].includes(task.feedbackState)) throw new Error("Invalid rubric task result.");
        if (task.isComplete !== (task.feedbackState === "completed_correct")) throw new Error("Inconsistent task feedback.");
        var expected = task.critical ? (task.isComplete ? task.pointsPossible : 0) : task.feedbackState === "not_attempted" ? 0 : Math.round(task.pointsPossible * task.correctCount / task.requiredCount * 100) / 100;
        if (Math.abs(task.pointsEarned - expected) > .000001) throw new Error("Task points disagree with evidence.");
        if (task.critical && !task.isComplete) critical.push(task.id.substring(3));
        raw += task.critical ? expected : task.feedbackState === "not_attempted" ? 0 : task.pointsPossible * task.correctCount / task.requiredCount;
        taskIds.add(task.id); earned += task.pointsEarned; maximum += task.pointsPossible;
      });
      if (Math.abs(maximum - 100) > .000001 || Math.abs(Math.round(earned * 100) / 100 - report.score) > .000001 || JSON.stringify(critical) !== JSON.stringify(report.criticalFailures) || report.passed !== ((report.sessionId ? raw : report.score) >= report.passingScore && critical.length === 0)) throw new Error("Overall grade disagrees with task results.");
      qualifies = raw >= 70 && critical.length === 0;
      report.objectives.forEach(function (objective) {
        var tasks = report.tasks.filter(t => t.objectiveId === objective.id);
        if (!tasks.length || Math.abs(tasks.reduce((n,t)=>n+t.pointsEarned,0)-objective.score) > .000001 || Math.abs(tasks.reduce((n,t)=>n+t.pointsPossible,0)-objective.maximumScore) > .000001 || objective.isComplete !== tasks.every(t=>t.isComplete)) throw new Error("Section grade disagrees with task results.");
      });
    }
    return qualifies;
  }
  function writeReport(report, baseIndex) {
    report.objectives.forEach(function (objective, index) {
      var prefix = "cmi.objectives." + index;
      set(prefix + ".id", objective.id);
      set(prefix + ".status", objective.isComplete ? "passed" : "failed");
      if (report.hasScore) {
        set(prefix + ".score.min", "0"); set(prefix + ".score.max", objective.maximumScore); set(prefix + ".score.raw", objective.score);
      }
    });
    report.items.forEach(function (item, index) {
      var prefix = "cmi.interactions." + (baseIndex + index);
      set(prefix + ".id", item.id);
      set(prefix + ".type", "true-false");
      set(prefix + ".objectives.0.id", item.objectiveId);
      set(prefix + ".correct_responses.0.pattern", "t");
      set(prefix + ".student_response", item.isComplete ? "t" : "f");
      set(prefix + ".result", item.isComplete ? "correct" : "wrong");
    });
    if (report.hasScore) {
      report.tasks.forEach(function (task, index) {
        var prefix = "cmi.interactions." + (baseIndex + report.items.length + index);
        set(prefix + ".id", task.id); set(prefix + ".type", "numeric");
        set(prefix + ".objectives.0.id", task.objectiveId);
        set(prefix + ".correct_responses.0.pattern", task.pointsPossible);
        set(prefix + ".student_response", task.pointsEarned);
        set(prefix + ".weighting", task.pointsPossible);
        set(prefix + ".result", task.isComplete ? "correct" : task.pointsEarned > 0 ? String(Math.round(task.pointsEarned / task.pointsPossible * 10000) / 10000) : "wrong");
      });
      set("cmi.core.score.min", "0"); set("cmi.core.score.max", "100"); set("cmi.core.score.raw", report.score);
    }
  }
  function submit(json) {
    initialize();
    if (!initialized || finished || state.mode === "local" || state.mode === "review" || state.submittedAttemptId) return state;
    try {
      var report = draft ? draft.report : JSON.parse(json);
      validate(report);
      archiveReport = report;
      if (metadata && metadata.pending && metadata.attemptId !== report.attemptId) throw new Error("Retry the original pending results before starting another LMS attempt.");
      if (!draft) {
        var count = read("cmi.interactions._count");
        if (!/^\d+$/.test(count)) throw new Error("The LMS returned an invalid interaction count.");
        draft = { report: report, baseIndex: metadata && metadata.pending ? metadata.baseIndex : Number(count) };
        if (!Number.isSafeInteger(draft.baseIndex) || draft.baseIndex < 0 || draft.baseIndex > 1000000) throw new Error("Invalid interaction index.");
      }
      if (!Number.isSafeInteger(draft.baseIndex) || draft.baseIndex < 0 || draft.baseIndex > 1000000) throw new Error("Invalid interaction index.");
      saveDraft(); state.hasPendingSubmission = true;
      metadata = { app: "tss-scorm", version: 1, pending: true, submitted: false, attemptId: report.attemptId, scenarioId: report.scenarioId, applicationVersion: report.applicationVersion, profileSeed: report.profileSeed, baseIndex: draft.baseIndex, itemCount: report.items.length + (report.hasScore ? report.tasks.length : 0), scoring: report.hasScore ? "graded" : "rubric-pending" };
      if (report.hasScore) metadata.rubric = { id: report.rubricId, version: report.rubricVersion, score: report.score, maximum: 100, passingScore: report.passingScore, passed: report.passed, criticalFailures: report.criticalFailures, tasks: report.tasks.map(t => [t.id,t.feedbackState,t.pointsEarned,t.pointsPossible,t.critical]) };
      var metaJson = JSON.stringify(metadata);
      if (metaJson.length > 4096) throw new Error("Submission metadata exceeds the SCORM 1.2 limit.");
      set("cmi.suspend_data", metaJson);
      commit(); // Preserve retry indexes before any interaction data can be auto-saved by the LMS.
      writeReport(report, draft.baseIndex);
      // Unscored scenarios retain completion-only reporting; scored scenarios use the frozen rubric decision.
      metadata.pending = false; metadata.submitted = true;
      set("cmi.suspend_data", JSON.stringify(metadata));
      set("cmi.core.lesson_status", report.hasScore ? (report.passed ? "passed" : "failed") : "completed");
      set("cmi.core.exit", "");
      commit();
      state.mode = "submitted"; state.submittedAttemptId = report.attemptId;
      state.message = report.hasScore ? "Results submitted to LMS: " + report.score + "/100 - " + (report.passed ? "PASS" : "FAIL") + (report.criticalFailures.length ? ". Critical failures: " + report.criticalFailures.join(", ") : ".") : "Results submitted to LMS. Completion and evaluated checks saved; numeric scoring awaits the rubric.";
      clearDraft();
    } catch (e) {
      // Keep the same indexes and frozen report on retry; never append duplicates after partial failure.
      if (metadata && draft) { metadata.pending = true; metadata.submitted = false; }
      fail(e.message || "LMS submission failed. Your results remain available; please retry.");
    }
    return state;
  }
  function checkpoint() {
    if (!initialized || finished || state.mode === "review" || state.submittedAttemptId) return;
    try {
      // A failed final commit must not become an unacknowledged completed attempt on page close.
      if (draft && metadata) {
        metadata.pending = true; metadata.submitted = false;
        set("cmi.suspend_data", JSON.stringify(metadata));
        set("cmi.core.lesson_status", "incomplete");
      }
      set("cmi.core.exit", state.submittedAttemptId ? "" : "suspend");
      commit();
    } catch (e) { fail(e.message || "LMS checkpoint failed."); }
  }
  function finish() {
    if (!initialized || finished) return;
    checkpoint();
    try { call("LMSFinish", [""]); finished = true; } catch (e) { fail(e.message || "LMS session could not close."); }
  }
  root.TssScorm = { getState: function () { initialize(); return state; }, submit: function (json) {
    initialize();
    if (root.TssAttemptArchive && json && state.mode === "connected") {
      var previous = root.TssAttemptArchive.getState(state.learnerId);
      try {
        if (previous.mode === "error" && previous.attemptId && previous.attemptId !== JSON.parse(json).attemptId) {
          root.TssAttemptArchive.retry(state);
          return state;
        }
      } catch (_) { /* The normal report validator handles malformed JSON. */ }
    }
    archiveReport = null;
    var result = submit(json);
    if (root.TssAttemptArchive) {
      if (archiveReport) root.TssAttemptArchive.submit(archiveReport, result);
      else root.TssAttemptArchive.retry(result);
    }
    return result;
  }, checkpoint: checkpoint, finish: finish,
    correction: {
      context: function () { initialize(); return { state: state, metadata: metadata, finished: finished }; },
      validate: validate,
      writeInitial: writeReport,
      interactionCount: function () { return Number(read("cmi.interactions._count")); },
      commit: function (next, status) {
        if (!initialized || finished || state.mode === "review") throw Error("The Moodle attempt is unavailable.");
        set("cmi.suspend_data", JSON.stringify(next));
        if (status) set("cmi.core.lesson_status", status);
        set("cmi.core.exit", next.finalized ? "" : "suspend");
        commit();
        metadata = next;
        if (next.finalized) {
          state.submittedAttemptId = next.run;
          state.mode = "submitted";
        }
      }
    }
  };
  if (root.document) root.document.addEventListener("visibilitychange", function () { if (root.document.hidden) checkpoint(); });
  if (root.addEventListener) root.addEventListener("pagehide", function (event) { if (event.persisted) checkpoint(); else finish(); });
  if (root.setInterval) root.setInterval(checkpoint, 60000);
})(window);
