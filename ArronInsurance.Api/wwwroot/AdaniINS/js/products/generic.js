// Generic product fallback. Each future product gets its own file and registry entry.
window.ProductGeneric = {
  render(record, detail) {
    const U = PortalUtils;
    const occupancy = detail?.occupancy ?? detail?.Occupancy ?? "";
    const fields = [
      ["Customer / Insured Name", detail?.insuredName ?? detail?.InsuredName ?? record.customer],
      ...(String(occupancy).trim() ? [["Occupancy", occupancy]] : []),
      ["Product", record.product], ["Policy Period", record.period],
      ["Sum Insured", record.sumInsured], ["Description", detail?.description ?? detail?.Description ?? record.description]
    ];
    document.getElementById("productResponseRows").innerHTML = fields.map((field, index) => {
      const value = field[0] === "Occupancy"
        ? `<input type="text" aria-label="Occupancy" value="${U.esc(field[1])}" readonly style="width:100%;box-sizing:border-box;height:34px;padding:6px 10px;border:1px solid #ced4da;border-radius:4px;font:inherit;">`
        : U.esc(field[1]);
      return `<tr><td>${index + 1}</td><td><strong>${U.esc(field[0])}</strong></td><td>${value}</td>${U.responseCells("product" + record.id, index)}</tr>`;
    }).join("");
    document.getElementById("cglAnnexureBlock")?.remove();
  }
};
