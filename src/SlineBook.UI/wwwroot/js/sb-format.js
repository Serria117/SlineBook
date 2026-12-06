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
    const d = (raw || "").replace(/\D/g, "").slice(0, 8);
    let out = d.slice(0, 2);
    if (d.length > 2) { out += "/" + d.slice(2, 4); }
    if (d.length > 4) { out += "/" + d.slice(4); }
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
  }
};
