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
  remove: function (key) {
    try {
      window.localStorage.removeItem(key);
    } catch (error) {
      throw new Error("This browser could not update local storage.");
    }
  },
  watchVisibility: function (helper) {
    if (window.__bibleSyncWatch) {
      return;
    }
    window.__bibleSyncWatch = true;
    var ping = function () {
      if (document.visibilityState === "visible") {
        helper.invokeMethodAsync("OnVisible");
      }
    };
    document.addEventListener("visibilitychange", ping);
    window.addEventListener("focus", ping);
  },
  show: function (element) {
    if (element && element.scrollIntoView) {
      element.scrollIntoView({ block: "center" });
    }
  },
  fragment: function () {
    return window.location.hash || "";
  },
  watchFragment: function (helper) {
    if (window.__bibleShareWatch) {
      return;
    }
    window.__bibleShareWatch = true;
    window.addEventListener("hashchange", function () {
      helper.invokeMethodAsync("OnHashChanged", window.location.hash || "");
    });
  },
  handoffPeek: function () {
    try {
      return window.sessionStorage.getItem("bible-reader.handoff.v1") || "";
    } catch (error) {
      return "";
    }
  },
  handoffClear: function () {
    try {
      window.sessionStorage.removeItem("bible-reader.handoff.v1");
    } catch (error) {
      // The prompt can still be dismissed for this visit.
    }
  },
  replace: function (url) {
    window.location.replace(url);
  },
  pageUrl: function () {
    return window.location.origin + window.location.pathname + window.location.search;
  },
  clearFragment: function () {
    var next = window.location.pathname + window.location.search;
    window.history.replaceState(null, "", next);
  },
  canShare: function () {
    return typeof navigator.share === "function";
  },
  copyText: function (text) {
    if (!navigator.clipboard || !navigator.clipboard.writeText) {
      throw new Error("This browser could not copy the link. Select it and copy it yourself.");
    }
    return navigator.clipboard.writeText(text);
  },
  nativeShare: function (url) {
    return navigator.share({
      title: "Bible bookmarks",
      text: "A set of Bible reading bookmarks.",
      url: url
    });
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
