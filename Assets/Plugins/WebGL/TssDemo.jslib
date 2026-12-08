mergeInto(LibraryManager.library, {
  TssDemo_GetState: function (attemptId) {
    var archive = window.TssDemoArchive;
    var state = archive ? archive.state(UTF8ToString(attemptId)) : { mode: "local", message: "Attempt storage is unavailable." };
    return stringToNewUTF8(JSON.stringify(state));
  },
  TssDemo_Submit: function (attemptId, report) {
    window.TssDemoArchive.submit(UTF8ToString(attemptId), UTF8ToString(report));
  }
});
