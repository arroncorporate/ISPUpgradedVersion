// Generic product fallback. Each future product gets its own file and registry entry.
window.ProductGeneric = {
  render(record, detail) {
    const U=PortalUtils;
    const fields=[
      ["Customer / Insured Name",detail.insuredName ?? record.customer],
      ["Product",record.product],["Policy Period",record.period],
      ["Sum Insured",record.sumInsured],["Description",detail.description ?? record.description]
    ];
    document.getElementById("productResponseRows").innerHTML=fields.map((f,i)=>
      `<tr><td>${i+1}</td><td><strong>${U.esc(f[0])}</strong></td><td>${U.esc(f[1])}</td>${U.responseCells("product"+record.id,i)}</tr>`
    ).join("");
    document.getElementById("cglAnnexureBlock")?.remove();
  }
};
