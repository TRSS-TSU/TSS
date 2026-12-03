mergeInto(LibraryManager.library, {
  TssScorm_GetState: function () {
    var state = window.TssScorm ? window.TssScorm.getState() : { mode: "local", message: "Local testing - LMS reporting unavailable." };
    return stringToNewUTF8(JSON.stringify(state));
  },
  TssScorm_Submit: function (report) {
    var state = window.TssScorm ? window.TssScorm.submit(UTF8ToString(report)) : { mode: "error", message: "SCORM bridge is missing from this WebGL template." };
    return stringToNewUTF8(JSON.stringify(state));
  }
});
