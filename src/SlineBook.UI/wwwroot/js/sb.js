// Keyboard shortcuts (brief §6.4) forwarded from the WebView to .NET (ShortcutService).
window.sb = window.sb || {};
window.sb.shortcuts = {
  attach(dotnet) {
    if (window.sb.shortcuts._attached) { return; }
    window.sb.shortcuts._attached = true;
    document.addEventListener("keydown", (e) => {
      const key = e.key.toLowerCase();
      let name = null;
      if (e.ctrlKey && !e.altKey && key === "s") name = e.shiftKey ? "save-draft" : "save";
      else if (e.ctrlKey && !e.altKey && key === "n") name = "new";
      else if (e.ctrlKey && !e.altKey && key === "k") name = "palette";
      else if (e.ctrlKey && !e.altKey && key === "w") name = "close";
      else if (!e.ctrlKey && !e.altKey && e.key === "F9") name = "post";
      else if (e.key === "Escape") {
        if (document.querySelector(".sb-combo-popup, .sb-date-popup")) { return; }
        name = "escape";
      }
      if (name) {
        e.preventDefault();
        dotnet.invokeMethodAsync("OnShortcut", name);
      }
    }, true);
  }
};

// A dialog whose form was replaced starts again from the top.
window.sbScrollDialogsTop = () => document.querySelectorAll(".sb-dialog-body").forEach((el) => { el.scrollTop = 0; });

// Prints one embedded document (a report preview) without the application around it.
window.sbPrintFrame = (frame) => { frame.contentWindow.focus(); frame.contentWindow.print(); };
