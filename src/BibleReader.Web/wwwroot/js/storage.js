window.bibleReaderStorage = {
  get: function (key) {
    try {
      return window.localStorage.getItem(key) || "";
    } catch (error) {
      throw new Error("This browser could not open local storage. The reading plan stays on this device, so storage has to be available.");
    }
  },
  set: function (key, value) {
    try {
      window.localStorage.setItem(key, value);
    } catch (error) {
      throw new Error("This browser could not save the reading plan.");
    }
  },
  show: function (element) {
    if (element && element.scrollIntoView) {
      element.scrollIntoView({ block: "center" });
    }
  },
  download: function (filename, text) {
    var blob = new Blob([text], { type: "application/json" });
    var url = URL.createObjectURL(blob);
    var link = document.createElement("a");
    link.href = url;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  }
};
