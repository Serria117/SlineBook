// As-you-type formatting of Vietnamese numbers (1.039.309,25) and dates (dd/MM/yyyy) in text inputs.
// The input keeps its caret on the same digit while separators are inserted; Blazor then reads the formatted text.
window.sb = window.sb || {};
window.sb.format = {
  number(raw, decimals, allowNegative) {
    let s = (raw || "").replace(/[^\d,\-]/g, "");
    const negative = allowNegative && s.startsWith("-");
    s = s.replace(/-/g, "");
    const comma = s.indexOf(",");
    let intPart = comma >= 0 ? s.slice(0, comma) : s;
    let frac = comma >= 0 ? s.slice(comma + 1).replace(/,/g, "") : null;
    if (decimals <= 0) { frac = null; } else if (frac !== null) { frac = frac.slice(0, decimals); }
    intPart = intPart.replace(/^0+(?=\d)/, "").replace(/\B(?=(\d{3})+(?!\d))/g, ".");
    return (negative ? "-" : "") + intPart + (frac !== null ? "," + frac : "");
  },

  date(raw) {
    const s = raw || "";
    const singleDay = /^(\d)\/$/.exec(s);
    if (singleDay) { return "0" + singleDay[1] + "/"; }
    const singleMonth = /^(\d{2})\/(\d)\/$/.exec(s);
    if (singleMonth) { return singleMonth[1] + "/0" + singleMonth[2] + "/"; }

    const d = s.replace(/\D/g, "").slice(0, 8);
    let out = d.slice(0, 2);
    if (d.length > 2) { out += "/" + d.slice(2, 4); }
    else if (d.length === 2 && s.endsWith("/")) { out += "/"; }
    if (d.length > 4) { out += "/" + d.slice(4); }
    else if (d.length === 4 && s.endsWith("/")) { out += "/"; }
    return out;
  },

  attach(el, kind, decimals, allowNegative) {
    if (!el || el._sbFormat) { return; }
    el._sbFormat = true;
    const significant = kind === "date" ? /\d/ : /[\d,\-]/;
    el.addEventListener("input", () => {
      const before = el.value;
      const caret = el.selectionStart ?? before.length;
      let seen = 0;
      for (let i = 0; i < caret; i++) { if (significant.test(before[i])) { seen++; } }
      const after = kind === "date" ? window.sb.format.date(before) : window.sb.format.number(before, decimals, allowNegative);
      if (after === before) { return; }
      el.value = after;
      let pos = 0;
      for (let count = 0; pos < after.length && count < seen; pos++) { if (significant.test(after[pos])) { count++; } }
      el.setSelectionRange(pos, pos);
    });
  },

  attachDate(el, dotnetRef) {
    if (!el || el._sbDateHandlers) { return; }

    const onKeyDown = (e) => {
      if (e.ctrlKey || e.metaKey || e.altKey) { return; }
      const navKeys = ["Backspace", "Delete", "ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "Home", "End", "Tab", "Enter", "Escape", "F4"];
      if (navKeys.includes(e.key) || e.key.length > 1) { return; }
      if (!/[\d/]/.test(e.key)) {
        e.preventDefault();
        if (dotnetRef) { dotnetRef.invokeMethodAsync("OnInvalidChar").catch(() => {}); }
      }
    };

    const onPaste = (e) => {
      const pasted = e.clipboardData?.getData("text") || "";
      if (/[^\d/\s]/.test(pasted) && dotnetRef) {
        dotnetRef.invokeMethodAsync("OnInvalidChar").catch(() => {});
      }
    };

    const onInput = () => {
      const before = el.value;
      if (/[^\d/]/.test(before) && dotnetRef) {
        dotnetRef.invokeMethodAsync("OnInvalidChar").catch(() => {});
      }
      const caret = el.selectionStart ?? before.length;
      let seen = 0;
      for (let i = 0; i < caret; i++) { if (/\d/.test(before[i])) { seen++; } }
      const after = window.sb.format.date(before);
      if (after === before) { return; }
      el.value = after;
      let pos = 0;
      for (let count = 0; pos < after.length && count < seen; pos++) { if (/\d/.test(after[pos])) { count++; } }
      if (caret === before.length && after.endsWith("/")) { pos = after.length; }
      el.setSelectionRange(pos, pos);
    };

    el.addEventListener("keydown", onKeyDown);
    el.addEventListener("paste", onPaste);
    el.addEventListener("input", onInput);
    el._sbDateHandlers = { onKeyDown, onPaste, onInput };
  },

  detachDate(el) {
    const h = el?._sbDateHandlers;
    if (!h) { return; }
    el.removeEventListener("keydown", h.onKeyDown);
    el.removeEventListener("paste", h.onPaste);
    el.removeEventListener("input", h.onInput);
    delete el._sbDateHandlers;
  }
};

window.sb.date = {
  position(anchorEl, popupEl) {
    if (!anchorEl || !popupEl) { return; }
    const rect = anchorEl.getBoundingClientRect();
    const popupRect = popupEl.getBoundingClientRect();
    const gap = 4;
    const margin = 8;
    let top = rect.bottom + gap;
    if (top + popupRect.height > window.innerHeight - margin && rect.top - popupRect.height - gap >= margin) {
      top = rect.top - popupRect.height - gap;
    }
    const maxLeft = Math.max(margin, window.innerWidth - popupRect.width - margin);
    const left = Math.min(Math.max(margin, rect.left), maxLeft);
    popupEl.style.top = Math.round(top) + "px";
    popupEl.style.left = Math.round(left) + "px";
    popupEl.style.visibility = "visible";
  },

  focus(el) {
    el?.focus();
  }
};
