const assert = require("node:assert/strict");
const fs = require("node:fs");
const test = require("node:test");
const vm = require("node:vm");

const directory = "Assets/WebGLTemplates/TssLmsResponsive/";
const scripts = ["scorm.js", "corrections.js"].map(name => fs.readFileSync(directory + name, "utf8"));
const run = "a".repeat(32), initial = "b".repeat(32), final = "c".repeat(32);
const checkpoint = JSON.stringify({ version: 1, run, scenario: "CAPSTONE", placements: ["wrong position"] });

function fixture(score, stage, attemptId, progression) {
  const objectives = [25, 25, 25, 25].map((maximumScore, index) => ({
    id: "WP" + (index + 1), maximumScore, isComplete: false, score: score / 4
  }));
  return JSON.stringify({
    schemaVersion: 2, sessionId: run, submissionStage: stage, attemptId, scenarioId: "CAPSTONE",
    hasScore: true, score, maximumScore: 100, passingScore: 70, passed: score >= 70,
    criticalFailures: [], items: [], rubricId: "B4", rubricVersion: "1", progression, objectives,
    tasks: objectives.map(({ id, score: pointsEarned, maximumScore: pointsPossible }) => ({
      id: "B4." + id, objectiveId: id, isComplete: false, critical: false,
      feedbackState: "partially_completed_incorrect", pointsEarned, pointsPossible,
      correctCount: score, requiredCount: 100
    }))
  });
}

function browser(values, data, receipts, failArchive = false) {
  let archiveState = { mode: "ready" };
  const indexedDB = { open() {
    const request = {};
    setImmediate(() => {
      request.result = { transaction() {
        const transaction = { objectStore() {
          const result = value => {
            const request = { result: structuredClone(value) };
            setImmediate(() => transaction.oncomplete());
            return request;
          };
          return {
            get: key => result(data.get(key)),
            put(keyValue, key) { data.set(key, structuredClone(keyValue)); return result(key); },
            delete(key) { data.delete(key); return result(); }
          };
        } };
        return transaction;
      } };
      request.onsuccess();
    });
    return request;
  } };
  const window = {
    indexedDB, setTimeout, location: { pathname: "/scorm/capstone" },
    API: {
      LMSInitialize: () => "true", LMSGetValue: name => values[name] || "",
      LMSSetValue: (name, value) => { values[name] = value; return "true"; },
      LMSCommit: () => "true", LMSFinish: () => "true", LMSGetLastError: () => "0"
    },
    TssAttemptArchive: {
      getState: () => archiveState,
      submit(report) {
        if (failArchive) { archiveState = { mode: "error", message: "Test archive interrupted" }; return; }
        receipts.set(report.attemptId, JSON.parse(JSON.stringify(report)));
        archiveState = { mode: "saved", attemptId: report.attemptId };
      }
    }
  };
  const context = vm.createContext({ window });
  scripts.forEach(script => vm.runInContext(script, context));
  return window.TssCorrections;
}

const lms = () => ({
  "cmi.core.student_id": "learner-1", "cmi.core.credit": "credit",
  "cmi.core.lesson_mode": "normal", "cmi.interactions._count": "0"
});
async function settle(bridge) {
  for (let i = 0; i < 100; i++) {
    const state = bridge.getState();
    if (!state.busy) return state;
    await new Promise(resolve => setTimeout(resolve, 1));
  }
  assert.fail("Browser operation did not settle");
}

test("break and relaunch after the official grade, then unlock on corrections and delete browser data", async () => {
  const values = lms(), data = new Map(), receipts = new Map();
  let bridge = browser(values, data, receipts);
  bridge.save(checkpoint, true);
  assert.match((await settle(bridge)).message, /You can close/);
  bridge = browser(values, data, receipts);
  await settle(bridge);
  assert.equal(bridge.read(), checkpoint);
  bridge.submit("initial", fixture(64, "initial", initial, false), checkpoint);
  assert.equal((await settle(bridge)).phase, "correction");
  assert.equal(values["cmi.core.score.raw"], "64");
  assert.equal(values["cmi.core.lesson_status"], "incomplete");
  bridge = browser(values, data, receipts);
  assert.equal((await settle(bridge)).phase, "correction");
  bridge.submit("final", fixture(70, "final", final, true), checkpoint);
  assert.equal((await settle(bridge)).phase, "done");
  assert.equal(values["cmi.core.lesson_status"], "passed");
  assert.equal(values["cmi.core.score.raw"], "64");
  assert.equal(receipts.size, 2);
  assert.equal(data.size, 0);
  assert.equal(bridge.read(), "");
});

test("an interrupted archive write retries the frozen initial stage after relaunch", async () => {
  const values = lms(), data = new Map(), receipts = new Map();
  let bridge = browser(values, data, receipts, true);
  bridge.submit("initial", fixture(70, "initial", initial, true), checkpoint);
  assert.equal((await settle(bridge)).pending, true);
  assert.equal(values["cmi.core.score.raw"], "70");
  bridge = browser(values, data, receipts);
  assert.equal((await settle(bridge)).pending, true);
  bridge.submit("initial", "", "");
  assert.equal((await settle(bridge)).phase, "correction");
  bridge.submit("final", fixture(64, "final", final, true), checkpoint);
  assert.equal((await settle(bridge)).phase, "done");
  assert.equal(values["cmi.core.lesson_status"], "passed");
  assert.equal(values["cmi.core.score.raw"], "70");
  assert.equal(receipts.get(initial).score, 70);
  assert.equal(receipts.get(final).score, 64);
  assert.equal(data.size, 0);
});
