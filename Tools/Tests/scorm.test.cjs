const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const path = require("node:path");
const code = fs.readFileSync(path.join(__dirname, "../../Assets/WebGLTemplates/TssLmsResponsive/scorm.js"), "utf8");
let passed = 0;
function test(name, run) { run(); passed++; console.log("PASS " + name); }
function report() {
  return { schemaVersion: 1, attemptId: "a".repeat(32), scenarioId: "capstone", applicationVersion: "test", profileSeed: 42,
    objectives: [1,2,3,4].map(n => ({ id: "WP" + n, isComplete: n === 1 })),
    items: [{id:"WP1.CableA",objectiveId:"WP1",isComplete:true},{id:"WP2.Hardening",objectiveId:"WP2",isComplete:false}] };
}
function harness(options = {}) {
  const values = options.values || { "cmi.core.lesson_status":"not attempted", "cmi.core.lesson_mode":"normal", "cmi.core.credit":"credit", "cmi.core.student_id":"LMS-123", "cmi.core.student_name":"Test Learner", "cmi.suspend_data":"", "cmi.interactions._count":"0" };
  const storage = options.storage || new Map(), writes = [], events = {}, calls = [];
  let error = "0", commits = 0, failField = options.failField, failInit = options.failInit;
  const api = {
    LMSInitialize() { calls.push("initialize"); if (failInit) { failInit=false; error="101"; return "false"; } error="0"; return "true"; },
    LMSGetValue(key) { error="0"; return values[key] || ""; }, LMSGetLastError() {return error;},
    LMSSetValue(key,value) { calls.push("set:"+key); if (failField===key) {failField=null;error="101";return "false";} error="0"; values[key]=value;writes.push([key,value]); const match=key.match(/^cmi.interactions.(\d+).id$/);if(match)values["cmi.interactions._count"]=String(Math.max(Number(values["cmi.interactions._count"]),Number(match[1])+1));return "true";},
    LMSCommit() {commits++;calls.push("commit");if(commits===options.failCommit){error="101";return "false";}error="0";return "true";},
    LMSFinish() {calls.push("finish");return "true";}
  };
  const window = { location:{pathname:"/scorm/index.html"}, sessionStorage:{getItem:k=>storage.get(k)||null,setItem:(k,v)=>{if(options.storageBlocked)throw Error("blocked");storage.set(k,v);},removeItem:k=>storage.delete(k)},document:{hidden:false,addEventListener:(n,f)=>events[n]=f},addEventListener:(n,f)=>events[n]=f,setInterval:f=>events.interval=f };
  window.parent=window;
  if(!options.local)window.API=api;
  if(options.parent){delete window.API;window.parent={API:api};window.parent.parent=window.parent;}
  if(options.opener){delete window.API;window.opener={API:api};Object.defineProperty(window,"parent",{get(){throw Error("cross-origin");}});}
  vm.runInNewContext(code,{window,Date,Set,Number,JSON,String,Array,Error});
  return {bridge:window.TssScorm,values,storage,writes,calls,events,window};
}
test("local hosting stays playable without pretending to save",()=>{const h=harness({local:true});assert.equal(h.bridge.getState().mode,"local");assert.equal(h.bridge.submit(JSON.stringify(report())).mode,"local");assert.equal(h.calls.length,0);});
test("parent API initializes once and starts incomplete",()=>{const h=harness({parent:true});assert.equal(h.bridge.getState().learnerId,"LMS-123");h.bridge.getState();assert.equal(h.calls.filter(x=>x==="initialize").length,1);assert.equal(h.values["cmi.core.lesson_status"],"incomplete");});
test("opener API works despite cross-origin parent",()=>{assert.equal(harness({opener:true}).bridge.getState().mode,"connected");});
test("reports objectives and checks without inventing a score",()=>{const h=harness();const state=h.bridge.submit(JSON.stringify(report()));assert.equal(state.mode,"submitted");assert.equal(h.values["cmi.core.lesson_status"],"completed");assert.equal(h.values["cmi.objectives.0.status"],"passed");assert.equal(h.values["cmi.objectives.1.status"],"failed");assert.equal(h.values["cmi.interactions.0.result"],"correct");assert.equal(h.values["cmi.interactions.1.result"],"wrong");assert.equal(h.values["cmi.interactions.1.student_response"],"f");assert(!h.writes.some(([key])=>key.includes("score")));assert(h.values["cmi.suspend_data"].length<4096);});
test("duplicate submission does not append interactions",()=>{const h=harness();h.bridge.submit(JSON.stringify(report()));const count=h.writes.length;h.bridge.submit(JSON.stringify(report()));assert.equal(h.writes.length,count);});
test("partial failure retries original frozen report at original indexes",()=>{const h=harness({failField:"cmi.interactions.1.result"});assert.equal(h.bridge.submit(JSON.stringify(report())).mode,"error");assert.equal(h.bridge.getState().hasPendingSubmission,true);const other=report();other.attemptId="b".repeat(32);assert.equal(h.bridge.submit(JSON.stringify(other)).mode,"submitted");assert.equal(h.values["cmi.interactions._count"],"2");assert.equal(JSON.parse(h.values["cmi.suspend_data"]).attemptId,"a".repeat(32));});
test("retry preserves interaction records already in the LMS",()=>{const h=harness();h.values["cmi.interactions._count"]="3";h.values["cmi.interactions.0.id"]="previous";h.bridge.submit(JSON.stringify(report()));assert.equal(h.values["cmi.interactions.0.id"],"previous");assert.equal(h.values["cmi.interactions.3.id"],"WP1.CableA");});
test("failed final commit stays retryable and checkpoint resets completion",()=>{const h=harness({failCommit:3});assert.equal(h.bridge.submit(JSON.stringify(report())).mode,"error");h.bridge.checkpoint();assert.equal(h.values["cmi.core.lesson_status"],"incomplete");assert.equal(JSON.parse(h.values["cmi.suspend_data"]).pending,true);assert.equal(h.bridge.submit("").mode,"submitted");assert.equal(h.values["cmi.interactions._count"],"2");});
test("pending report can retry after page reload",()=>{const first=harness({failField:"cmi.interactions.1.result"});first.bridge.submit(JSON.stringify(report()));first.bridge.checkpoint();const next=harness({values:first.values,storage:first.storage});assert.equal(next.bridge.getState().hasPendingSubmission,true);assert.equal(next.bridge.submit("").mode,"submitted");assert.equal(next.values["cmi.interactions._count"],"2");});
test("finalized attempt is read-only after page reload",()=>{const h=harness();h.bridge.submit(JSON.stringify(report()));const next=harness({values:h.values,storage:h.storage});assert.equal(next.bridge.getState().mode,"submitted");assert.equal(next.writes.length,0);});
for(const mode of ["browse","review"])test(mode+" mode never changes grades",()=>{const h=harness();h.values["cmi.core.lesson_mode"]=mode;assert.equal(h.bridge.submit(JSON.stringify(report())).mode,"review");h.bridge.checkpoint();assert.equal(h.writes.length,0);});
test("no-credit launch is read-only",()=>{const h=harness();h.values["cmi.core.credit"]="no-credit";assert.equal(h.bridge.submit(JSON.stringify(report())).mode,"review");assert.equal(h.writes.length,0);});
test("initialization errors can retry without duplicate successful initialize",()=>{const h=harness({failInit:true});assert.equal(h.bridge.getState().mode,"error");assert.equal(h.bridge.getState().mode,"connected");h.bridge.getState();assert.equal(h.calls.filter(x=>x==="initialize").length,2);});
test("invalid payload cannot write result data",()=>{const h=harness();h.bridge.getState();const before=h.writes.length;const r=report();r.items[1].id=r.items[0].id;assert.equal(h.bridge.submit(JSON.stringify(r)).mode,"error");assert.equal(h.writes.length,before);});
test("blocked browser storage still permits same-page retry",()=>{const h=harness({storageBlocked:true,failField:"cmi.interactions.1.result"});h.bridge.submit(JSON.stringify(report()));assert.equal(h.bridge.submit("").mode,"submitted");});
test("missing pending draft cannot overwrite another attempt",()=>{const h=harness({failField:"cmi.interactions.1.result"});h.bridge.submit(JSON.stringify(report()));h.bridge.checkpoint();const next=harness({values:h.values});next.bridge.getState();const r=report();r.attemptId="b".repeat(32);assert.equal(next.bridge.submit(JSON.stringify(r)).mode,"error");assert.equal(next.values["cmi.interactions._count"],"2");});
test("visibility checkpoint and finish do not finalize unfinished exercise",()=>{const h=harness();h.bridge.getState();h.window.document.hidden=true;h.events.visibilitychange();h.events.pagehide({persisted:false});assert.equal(h.values["cmi.core.lesson_status"],"incomplete");assert.equal(h.values["cmi.core.exit"],"suspend");assert.equal(h.calls.filter(x=>x==="finish").length,1);h.bridge.finish();assert.equal(h.calls.filter(x=>x==="finish").length,1);});
test("a later checkpoint cannot reopen a finalized result",()=>{const h=harness({failCommit:4});h.bridge.submit(JSON.stringify(report()));const before=h.writes.length;h.bridge.checkpoint();assert.equal(h.bridge.getState().mode,"submitted");assert.equal(h.writes.length,before);});
function scoredReport(failedIds=[], partialId=null) {
  const d=JSON.parse(fs.readFileSync(path.join(__dirname,"../../Assets/StreamingAssets/Scenarios/capstone.json"),"utf8"));
  const r=report();r.schemaVersion=2;r.hasScore=true;r.maximumScore=100;r.passingScore=70;r.rubricId=d.rubric.id;r.rubricVersion=d.rubric.version;
  r.tasks=d.rubric.tasks.map(t=>{const complete=!failedIds.includes(t.id)&&partialId!==t.id;const partial=partialId===t.id;return {id:"B4."+t.id,objectiveId:"WP"+t.workPackage,isComplete:complete,critical:t.critical,pointsPossible:t.points,pointsEarned:complete?t.points:partial?Math.round(t.points/4*100)/100:0,feedbackState:complete?"completed_correct":partial?"partially_completed_incorrect":"completed_incorrect",correctCount:complete?4:partial?1:0,requiredCount:4};});
  r.score=Math.round(r.tasks.reduce((n,t)=>n+t.pointsEarned,0)*100)/100;
  r.criticalFailures=r.tasks.filter(t=>t.critical&&!t.isComplete).map(t=>t.id.substring(3));r.passed=r.score>=70&&!r.criticalFailures.length;
  r.objectives=r.objectives.map(o=>{const tasks=r.tasks.filter(t=>t.objectiveId===o.id);return {...o,isComplete:tasks.every(t=>t.isComplete),score:tasks.reduce((n,t)=>n+t.pointsEarned,0),maximumScore:tasks.reduce((n,t)=>n+t.pointsPossible,0)};});return r;
}
test("scored report writes overall and section grades",()=>{const h=harness(),r=scoredReport();assert.equal(h.bridge.submit(JSON.stringify(r)).mode,"submitted");assert.equal(h.values["cmi.core.score.raw"],"100");assert.equal(h.values["cmi.core.score.min"],"0");assert.equal(h.values["cmi.core.score.max"],"100");assert.equal(h.values["cmi.core.lesson_status"],"passed");assert.equal(h.values["cmi.objectives.0.score.raw"],"25");assert.equal(h.values["cmi.objectives.1.score.max"],"30");assert.equal(h.values["cmi.interactions._count"],String(r.items.length+18));});
test("ninety points still fails a critical task",()=>{const h=harness(),r=scoredReport(["3.4"]);assert.equal(h.bridge.submit(JSON.stringify(r)).mode,"submitted");assert.equal(h.values["cmi.core.score.raw"],"90");assert.equal(h.values["cmi.core.lesson_status"],"failed");assert.deepEqual(JSON.parse(h.values["cmi.suspend_data"]).rubric.criticalFailures,["3.4"]);});
test("partial points and feedback remain visible per task",()=>{const h=harness(),r=scoredReport([],"1.1");h.bridge.submit(JSON.stringify(r));const prefix="cmi.interactions."+r.items.length;assert.equal(h.values[prefix+".id"],"B4.1.1");assert.equal(h.values[prefix+".student_response"],"1");assert.equal(h.values[prefix+".weighting"],"4");assert.equal(h.values[prefix+".result"],"0.25");assert.equal(h.values["cmi.core.score.raw"],"97");assert.equal(JSON.parse(h.values["cmi.suspend_data"]).rubric.tasks[0][1],"partially_completed_incorrect");assert(h.values["cmi.suspend_data"].length<=4096);});
test("inconsistent overall score is rejected before grade writes",()=>{const h=harness(),r=scoredReport();r.score=99;assert.equal(h.bridge.submit(JSON.stringify(r)).mode,"error");assert(!h.writes.some(([key])=>key.includes("score")));});
test("critical partial credit is rejected",()=>{const h=harness(),r=scoredReport(["3.4"]);r.tasks.find(t=>t.id==="B4.3.4").pointsEarned=5;assert.equal(h.bridge.submit(JSON.stringify(r)).mode,"error");assert(!h.writes.some(([key])=>key.includes("score")));});
test("scored partial save retries at the original task indexes",()=>{const r=scoredReport([],"1.1"),h=harness({failField:"cmi.interactions."+r.items.length+".student_response"});assert.equal(h.bridge.submit(JSON.stringify(r)).mode,"error");assert.equal(h.bridge.submit("").mode,"submitted");assert.equal(h.values["cmi.interactions._count"],String(r.items.length+18));assert.equal(h.values["cmi.core.score.raw"],"97");});
const reportArg=process.argv.indexOf("--report");
if(reportArg>=0)test("actual Unity PDU report survives the complete transport",()=>{const r=JSON.parse(fs.readFileSync(process.argv[reportArg+1],"utf8")),h=harness();assert.equal(r.score,1);assert.equal(h.bridge.submit(JSON.stringify(r)).mode,"submitted");assert.equal(h.values["cmi.core.score.raw"],"1");assert.equal(h.values["cmi.core.lesson_status"],"failed");assert.equal(h.values["cmi.interactions."+r.items.length+".student_response"],"1");});
console.log(passed+" SCORM transport checks passed.");
