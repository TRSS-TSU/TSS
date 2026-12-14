mergeInto(LibraryManager.library, {
  TssBinder_Open: function () { return window.TssBinder && window.TssBinder.open() ? 1 : 0; },
  TssBinder_Update: function (json) { window.TssBinder && window.TssBinder.update(UTF8ToString(json)); },
  TssCorrection_State: function () {
    return stringToNewUTF8(JSON.stringify(window.TssCorrections.getState()));
  },
  TssCorrection_Read: function () {
    return stringToNewUTF8(window.TssCorrections.read());
  },
  TssCorrection_InitialReport: function () {
    return stringToNewUTF8(window.TssCorrections.initialReport());
  },
  TssCorrection_Save: function (json, manual) {
    return window.TssCorrections.save(UTF8ToString(json), !!manual) ? 1 : 0;
  },
  TssCorrection_Submit: function (stage, report, snapshot) {
    window.TssCorrections.submit(UTF8ToString(stage), UTF8ToString(report), UTF8ToString(snapshot));
  },
  TssCorrection_Close: function () {
    window.TssCorrections.close();
  },
  TssArchive_GetState: function () {
    var lms = window.TssScorm ? window.TssScorm.getState() : {};
    var state = window.TssAttemptArchive ? window.TssAttemptArchive.getState(lms.learnerId) : { mode: "disabled", message: "" };
    return stringToNewUTF8(JSON.stringify(state));
  },
  TssScorm_GetState: function () {
    var state = window.TssScorm ? window.TssScorm.getState() : { mode: "local", message: "Local testing - LMS reporting unavailable." };
    return stringToNewUTF8(JSON.stringify(state));
  },
  TssScorm_Submit: function (report) {
    var state = window.TssScorm ? window.TssScorm.submit(UTF8ToString(report)) : { mode: "error", message: "SCORM bridge is missing from this WebGL template." };
    return stringToNewUTF8(JSON.stringify(state));
  }
});
