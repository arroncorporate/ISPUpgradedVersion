// Submitted RFQ list is intentionally API-backed; no fabricated demo records.
window.PortalSubmitted = {
  async load() {
    const body=document.getElementById("submittedRows");
    if(!body)return;
    body.innerHTML='<tr><td colspan="10">Submitted RFQ API is not configured yet.</td></tr>';
  }
};
