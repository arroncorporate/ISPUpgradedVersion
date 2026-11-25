window.PortalUtils = {
  esc(value) {
    return String(value ?? "").replace(/[&<>"']/g, c => ({
      "&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"
    }[c]));
  },
  value(obj, ...keys) {
    for (const key of keys) {
      const v = obj?.[key];
      if (v !== undefined && v !== null && v !== "") return v;
    }
    return "-";
  },
  showMessage(message) {
    const el = document.getElementById("messageBox");
    if (!el) { alert(message); return; }
    el.textContent = message;
    el.classList.add("show");
    clearTimeout(window.PortalUtils.messageTimer);
    window.PortalUtils.messageTimer = setTimeout(() => el.classList.remove("show"), 4500);
  },
  responseCells(key, index) {
    return `<td class="agreed-cell">
      <label class="radio-label"><input type="radio" name="${key}_agreed_${index}" value="Yes" checked>Yes</label>
      <label class="radio-label"><input type="radio" name="${key}_agreed_${index}" value="No">No</label>
    </td><td class="remark-cell"><input type="text" name="${key}_remark_${index}" placeholder="Enter remark"></td>`;
  }
};
