// Shared response form helpers. Product modules supply their own fields.
window.PortalResponseForm = {
  renderRows(hostId, rows, responseKey) {
    const host = document.getElementById(hostId);
    if (!host) return;
    host.innerHTML = rows.map((row, index) => `
      <tr>
        <td>${index + 1}</td>
        <td><strong>${PortalUtils.esc(row.label)}</strong></td>
        <td>${PortalUtils.esc(row.value ?? "-")}</td>
        ${PortalUtils.responseCells(responseKey, index)}
      </tr>
    `).join("");
  },
  collect(host = document) {
    const values = {};
    host.querySelectorAll('input[type="radio"]:checked').forEach(el => values[el.name] = el.value);
    host.querySelectorAll('input[type="text"][name*="_remark_"]').forEach(el => values[el.name] = el.value.trim());
    return values;
  },
  validateOverallRemark(id = "productOverallRemark") {
    const el = document.getElementById(id);
    if (!el || !el.value.trim()) {
      el?.focus();
      PortalUtils.showMessage("Please enter the Overall Remark before submitting.");
      return false;
    }
    return true;
  }
};
