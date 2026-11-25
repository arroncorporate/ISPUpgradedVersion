// IAR Insurance Company Portal - front-end demo
// Replace sample RFQ values with data from your approved backend API.
// Submit/Save currently validate and show a demo message; they do not call Adani or save to SQL.

const iarItems = [
  {type:"item",no:"1",particular:"Name of Insured",description:"Adani Electricity Puducherry Limited, Adani Electricity Pune Limited"},
  {type:"item",no:"2",particular:"Address",description:"As provided in the RFQ"},
  {type:"item",no:"3",particular:"Additional Insured",description:"NA"},
  {type:"item",no:"4",particular:"Occupancy",description:"Aerial Ropeway including trolley stations"},
  {type:"item",no:"5",particular:"Type of Policy",description:"IAR/ Mega policy"},
  {type:"item",no:"6",particular:"Policy Period",description:"14-Oct-2026 to 13-Oct-2027 (Both Days Inclusive)"},
  {type:"item",no:"7",particular:"Subject Matter Insured",description:"As provided in the RFQ"},
  {type:"item",no:"8",particular:"Coverage",description:"As provided in the RFQ"},
  {type:"item",no:"9",particular:"Business Interruption cover",description:"FLOP & MLOP required;"},
  {type:"item",no:"10",particular:"Indemnity Period (Loss of Profit etc)",description:"12 months"},
  {type:"item",no:"11",particular:"Sum Insured (Bifurcation in Annexure)",description:"2,38,92,15,218.00"},
  {type:"group",no:"12",particular:"ADD ON COVER:",description:"Values"},
  {type:"item",no:"",particular:"Omission to insure additions, alterations, extensions",description:""},
  {type:"item",no:"",particular:"Spontaneous Combustion",description:"As per RFQ"},
  {type:"item",no:"",particular:"Leakage and Contamination",description:"As per RFQ"},
  {type:"group",no:"13",particular:"Clauses",description:""},
  {type:"item",no:"",particular:"Reinstatement Clause",description:""},
  {type:"item",no:"",particular:"Local Authorities Clause",description:""},
  {type:"item",no:"",particular:"Designation of Property clause",description:""},
  {type:"item",no:"",particular:"Held in Trust Clause",description:""},
  {type:"item",no:"",particular:"Declaration Clause",description:""},
  {type:"item",no:"",particular:"72 Hours Clause",description:""},
  {type:"group",no:"14",particular:"Special Conditions",description:"As provided in the RFQ"}
];

const annexureItems = [
  {company:"Adani Electricity Puducherry Limited",md:"2,34,23,66,664",mbd:"0",stocks:"0",bi:"0",total:"2,34,23,66,664"},
  {company:"Adani Electricity Pune Limited",md:"4,68,48,554",mbd:"0",stocks:"0",bi:"0",total:"4,68,48,554"}
];

const claimSections = [
  {title:"CLAIMS EXPERIENCE",company:"Adani Electricity Puducherry Limited",rows:[
    ["2021-2022","45,646.000","4,69,292.000","1028%","item"],
    ["TOTAL","45,646.000","4,69,292.000","1028%","total"],
    ["TOTAL","91,292.000","9,38,584.000","1028%","total"]
  ]},
  {title:"TOTAL (Consolidated)",company:"",rows:[
    ["2021-2022","45,646.000","4,69,292.000","1028%","item"],
    ["TOTAL","45,646.000","4,69,292.000","1028%","total"],
    ["TOTAL","91,292.000","9,38,584.000","1028%","total"]
  ]},
  {title:"TOTAL (Consolidated)",company:"",rows:[
    ["2021-2022","91,292.000","9,38,584.000","1028%","item"],
    ["TOTAL","91,292.000","9,38,584.000","1028%","total"],
    ["TOTAL","1,82,584.000","18,77,168.000","1028%","total"]
  ]}
];

function esc(value) {
  return String(value ?? "").replace(/[&<>"']/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
}
function responseCells(key, index) {
  return `<td class="agreed-cell">
      <label class="radio-label"><input type="radio" name="${key}_agreed_${index}" value="Yes" checked>Yes</label>
      <label class="radio-label"><input type="radio" name="${key}_agreed_${index}" value="No">No</label>
    </td>
    <td class="remark-cell"><input type="text" name="${key}_remark_${index}" aria-label="Remark" placeholder="Enter remark"></td>`;
}
function renderIar() {
  const tbody = document.getElementById("iarRows");
  tbody.innerHTML = iarItems.map((item,i) => {
    if (item.type === "group") {
      return `<tr class="group-row"><td class="num">${esc(item.no)}</td><td>${esc(item.particular)}</td><td>${esc(item.description)}</td><td></td><td></td></tr>`;
    }
    return `<tr><td class="num">${esc(item.no)}</td><td class="particular">${esc(item.particular)}</td><td class="description">${esc(item.description)}</td>${responseCells("iar",i)}</tr>`;
  }).join("");
}
function renderAnnexure() {
  document.getElementById("annexureRows").innerHTML = annexureItems.map((r,i) =>
    `<tr><td>${esc(r.company)}</td><td class="number">${esc(r.md)}</td><td class="number">${esc(r.mbd)}</td><td class="number">${esc(r.stocks)}</td><td class="number">${esc(r.bi)}</td><td class="number"><strong>${esc(r.total)}</strong></td>${responseCells("annexure",i)}</tr>`
  ).join("");
  document.getElementById("annexureFoot").innerHTML =
    `<tr class="total-row"><td>Total</td><td class="number">2,38,92,15,218</td><td class="number">0</td><td class="number">0</td><td class="number">0</td><td class="number">2,38,92,15,218</td>${responseCells("annexure","total")}</tr>`;
}
function renderClaims() {
  document.getElementById("claimsSections").innerHTML = claimSections.map((section,s) => {
    const company = section.company ? `<div class="claims-company">${esc(section.company)}</div>` : "";
    const rows = section.rows.map((r,i) =>
      `<tr class="${r[4] === "total" ? "total-row" : ""}">
        <td>${esc(r[0])}</td><td>${esc(r[1])}</td><td>${esc(r[2])}</td><td>${esc(r[3])}</td>${responseCells("claim"+s,i)}
      </tr>`
    ).join("");
    return `<div class="claims-block">
      <div class="claims-heading">${esc(section.title)}</div>${company}
      <table class="claims-table"><thead><tr><th>Year</th><th>Premium bef. GST</th><th>Incurred claims</th><th>Claims Ratio</th><th class="agreed-col">Agreed</th><th class="remark-col">Remark</th></tr></thead><tbody>${rows}</tbody></table>
    </div>`;
  }).join("");
}
function showMessage(message) {
  const el = document.getElementById("messageBox");
  el.textContent = message;
  el.classList.add("show");
  window.clearTimeout(showMessage.timer);
  showMessage.timer = window.setTimeout(() => el.classList.remove("show"), 4500);
}
function collectResponse() {
  const values = {};
  document.querySelectorAll("input[type=radio]:checked").forEach(el => values[el.name] = el.value);
  document.querySelectorAll('input[type="text"][name*="_remark_"]').forEach(el => values[el.name] = el.value.trim());
  return {
    rfqNo: document.getElementById("rfqNo").textContent.trim(),
    overallRemark: document.getElementById("overallRemark").value.trim(),
    responses: values,
    quotationFileName: document.getElementById("quotationFile").files[0]?.name || null
  };
}
document.querySelectorAll(".tab").forEach(button => {
  button.addEventListener("click", () => {
    document.querySelectorAll(".tab").forEach(b => b.classList.toggle("active", b === button));
    document.querySelectorAll(".tab-panel").forEach(panel => panel.classList.toggle("active", panel.id === button.dataset.tab));
  });
});
document.getElementById("saveDraftBtn").addEventListener("click", () => {
  const payload = collectResponse();
  try { sessionStorage.setItem("iarRfqDraftDemo", JSON.stringify(payload)); } catch (_) {}
  showMessage("Draft saved in this browser for demo only. Connect the Save Draft API for permanent storage.");
});
document.getElementById("submitBtn").addEventListener("click", () => {
  const overall = document.getElementById("overallRemark").value.trim();
  if (!overall) {
    document.getElementById("overallRemark").focus();
    showMessage("Please enter the Overall Remark before submitting.");
    return;
  }
  const payload = collectResponse();
  console.log("IAR RFQ response payload (demo only):", payload);
  showMessage("Demo validation passed. Connect the backend API to submit this response to Adani Portal.");
});
document.getElementById("logoutBtn").addEventListener("click", () => showMessage("Connect this button to your portal's logout endpoint."));
document.getElementById("appointmentBtn").addEventListener("click", () => showMessage("Connect the Appointment Request form/API to enable this module."));
document.getElementById("communicationBtn").addEventListener("click", () => showMessage("Connect the Other Communication form/API to enable this module."));

renderIar();
renderAnnexure();
renderClaims();


// Submitted RFQ demo list. Replace with GET /api/insurance/rfqs/submitted (or your approved API).
const submittedRfqs = [
  {id:"RFQ-2026-001",received:"15-Oct-2026",customer:"Adani Electricity Puducherry Limited",product:"IAR",period:"14-Oct-2026 to 13-Oct-2027",submitted:"22-Oct-2026 12:35",agreed:"Yes",remark:"Quoted as per discussed terms.",status:"Submitted",
   history:[{version:"V1",date:"22-Oct-2026 12:35",user:"Insurance Company User",agreed:"Yes",remark:"Quoted as per discussed terms.",status:"Submitted"}]},
  {id:"RFQ-2026-002",received:"14-Oct-2026",customer:"Adani Electricity Pune Limited",product:"IAR",period:"14-Oct-2026 to 13-Oct-2027",submitted:"21-Oct-2026 16:10",agreed:"No",remark:"Please review expected rate.",status:"Resubmitted",
   history:[{version:"V1",date:"20-Oct-2026 11:20",user:"Insurance Company User",agreed:"No",remark:"Rate not acceptable.",status:"Submitted"},{version:"V2",date:"21-Oct-2026 16:10",user:"Insurance Company User",agreed:"No",remark:"Please review expected rate.",status:"Resubmitted"}]},
  {id:"RFQ-2026-003",received:"10-Oct-2026",customer:"Adani Electricity Puducherry Limited",product:"IAR",period:"14-Oct-2026 to 13-Oct-2027",submitted:"18-Oct-2026 10:05",agreed:"Yes",remark:"Final response accepted.",status:"Closed",
   history:[{version:"V1",date:"18-Oct-2026 10:05",user:"Insurance Company User",agreed:"Yes",remark:"Final response accepted.",status:"Submitted"},{version:"V2",date:"19-Oct-2026 09:40",user:"Adani Portal",agreed:"Yes",remark:"Closed after review.",status:"Closed"}]}
];
function statusClass(status) {
  if (status === "Closed") return "status-closed";
  if (status === "Resubmitted") return "status-resubmitted";
  return "status-submitted";
}
function renderSubmittedRfqs() {
  const q = (document.getElementById("submittedSearch")?.value || "").toLowerCase();
  const status = document.getElementById("submittedStatusFilter")?.value || "";
  const filtered = submittedRfqs.filter(r =>
    (!q || [r.id,r.customer,r.product,r.remark].some(v => v.toLowerCase().includes(q))) &&
    (!status || r.status === status)
  );
  const tbody = document.getElementById("submittedRows");
  if (!tbody) return;
  tbody.innerHTML = filtered.map(r => `<tr>
    <td><strong>${esc(r.quoteNumber || r.id)}</strong></td><td>${esc(r.received)}</td><td>${esc(r.customer)}</td>
    <td>${esc(r.product)}</td><td>${esc(r.period)}</td><td>${esc(r.submitted)}</td>
    <td>${esc(r.agreed)}</td><td>${esc(r.remark)}</td>
    <td><span class="status-pill ${statusClass(r.status)}">${esc(r.status)}</span></td>
    <td><div class="action-buttons"><button class="small-btn" data-history="${esc(r.id)}">View History</button>
    <button class="small-btn primary" data-reopen="${esc(r.id)}" ${r.status === "Closed" ? "disabled" : ""}>Reopen/Edit</button></div></td>
  </tr>`).join("") || `<tr><td colspan="10">No submitted RFQs found.</td></tr>`;
  tbody.querySelectorAll("[data-history]").forEach(btn => btn.addEventListener("click", () => renderHistory(btn.dataset.history)));
  tbody.querySelectorAll("[data-reopen]").forEach(btn => btn.addEventListener("click", () => {
    const record = submittedRfqs.find(r => r.id === btn.dataset.reopen);
    if (!record || record.status === "Closed") return;
    document.getElementById("rfqNo").textContent = record.id;
    document.getElementById("customerName").textContent = record.customer;
    switchView("rfq");
    showMessage("Demo only: RFQ selected for editing. Connect the secure backend to load its response data.");
  }));
}
function renderHistory(id) {
  const record = submittedRfqs.find(r => r.id === id);
  const host = document.getElementById("submissionHistory");
  if (!record || !host) return;
  host.innerHTML = `<div class="history-heading"><strong>${esc(record.id)}</strong> — ${esc(record.customer)}</div>
    <div class="table-wrap"><table class="history-table"><thead><tr><th>Version</th><th>Date</th><th>Updated By</th><th>Agreed</th><th>Remark</th><th>Status</th></tr></thead>
    <tbody>${record.history.map(h => `<tr><td>${esc(h.version)}</td><td>${esc(h.date)}</td><td>${esc(h.user)}</td><td>${esc(h.agreed)}</td><td>${esc(h.remark)}</td><td>${esc(h.status)}</td></tr>`).join("")}</tbody></table></div>`;
}
function switchView(view) {
  const views = {
    dashboard: document.getElementById("dashboardView"),
    submitted: document.getElementById("submittedView"),
    rfq: document.getElementById("rfqListView"),
    rfqDetail: document.getElementById("rfqView"),
    product: document.getElementById("productView")
  };
  Object.entries(views).forEach(([key, el]) => el?.classList.toggle("active", key === view));
  document.querySelectorAll(".sidebar a").forEach(a => {
    const target = a.dataset.view;
    a.classList.toggle("active", target === view);
  });
  if (view === "submitted") renderSubmittedRfqs();
  if (view === "rfq") renderRfqList();
}
document.querySelectorAll('.sidebar a[data-view]').forEach(a => a.addEventListener("click", e => {
  e.preventDefault(); switchView(a.dataset.view);
}));
document.querySelectorAll("[data-open-view]").forEach(card => card.addEventListener("click", () => switchView(card.dataset.openView)));
document.getElementById("backToRfqBtn")?.addEventListener("click", () => switchView("dashboard"));
document.getElementById("submittedSearch")?.addEventListener("input", renderSubmittedRfqs);
document.getElementById("submittedStatusFilter")?.addEventListener("change", renderSubmittedRfqs);


// Multiple-product RFQ list loaded from the Insurance Company Portal backend API.
let rfqRecords = [];

async function loadRfqRecords() {
  const body = document.getElementById("rfqListRows");
  if (body) {
    body.innerHTML = `<tr><td colspan="9">Loading RFQs...</td></tr>`;
  }

  try {
    // Portal login stores these values in sessionStorage.
    const loginId = sessionStorage.getItem("loginId");
    const token = sessionStorage.getItem("authToken");

    const response = await fetch("/api/cgl/insurance-company/rfqs", {
      method: "GET",
      headers: {
        "Accept": "application/json",
        ...(token ? { "Authorization": `Bearer ${token}` } : {}),
        ...(loginId ? { "X-Login-Id": loginId } : {})
      }
    });

    if (!response.ok) {
      throw new Error(`RFQ API failed: HTTP ${response.status}`);
    }

    const data = await response.json();
    // Supports either a JSON array or { data: [...] } / { items: [...] } response.
    const records = Array.isArray(data) ? data :
      (Array.isArray(data.data) ? data.data :
      (Array.isArray(data.items) ? data.items : []));

    rfqRecords = records.map(r => ({
      // Keep the internal ID for View/API calls; show Quote Number as RFQ No.
      id: String(r.id ?? r.rfqId ?? r.quoteId ?? r.quotationId ?? ""),
      quoteNumber: String(r.quoteNumber ?? r.QuoteNumber ?? r.quoteNo ?? r.QuoteNo ?? r.rfqNo ?? r.RFQNo ?? r.id ?? ""),
      quoteId: r.quoteId ?? r.QuoteId ?? r.id ?? r.rfqId,
      quotationId: r.quotationId ?? r.QuotationId ?? null,
      received: r.received ?? r.receivedDate ?? r.sentDate ?? "",
      customer: r.customer ?? r.insured ?? r.insuredName ?? "",
      product: r.product ?? r.productCode ?? "CGL",
      period: r.period ?? r.policyPeriod ?? "",
      sumInsured: r.sumInsured ?? r.limit ?? "",
      status: r.status ?? "New",
      description: r.description ?? r.coverageDescription ?? "",
      cglDetails: r.cglDetails ?? r.CglDetails ?? r.details ?? null,
      annexure: r.annexure ?? r.Annexure ?? r.annexureItems ?? r.AnnexureItems ?? null
    }));

    renderRfqList();
  } catch (error) {
    console.error("Unable to load assigned RFQs:", error);
    rfqRecords = [];
    if (body) {
      body.innerHTML = `<tr><td colspan="9">Unable to load RFQs. Please refresh or contact support.</td></tr>`;
    }
  }
}
function renderRfqList(){
 const body=document.getElementById("rfqListRows"); if(!body)return;
 const q=(document.getElementById("rfqSearch")?.value||"").toLowerCase();
 const product=document.getElementById("productFilter")?.value||"";
 const status=document.getElementById("rfqStatusFilter")?.value||"";
 const rows=rfqRecords.filter(r=>(!q||[r.quoteNumber,r.id,r.customer,r.product].some(v=>String(v||"").toLowerCase().includes(q)))&&(!product||r.product===product)&&(!status||r.status===status));
 body.innerHTML=rows.map((r,i)=>`<tr><td>${i+1}</td><td><strong>${esc(r.quoteNumber || r.id)}</strong></td><td>${esc(r.received)}</td><td>${esc(r.customer)}</td><td>${esc(r.product)}</td><td>${esc(r.period)}</td><td>${esc(r.sumInsured)}</td><td><span class="status-pill ${r.status==="Submitted"?"status-submitted":r.status==="In Progress"?"status-resubmitted":"status-closed"}">${esc(r.status)}</span></td><td><button class="rfq-view-btn" data-view-rfq="${esc(r.id)}" type="button">View</button></td></tr>`).join("")||`<tr><td colspan="9">No RFQs found.</td></tr>`;
 body.querySelectorAll("[data-view-rfq]").forEach(b=>b.addEventListener("click",()=>openRfq(b.dataset.viewRfq)));
}
function cglValue(obj, ...keys) {
  for (const key of keys) {
    const value = obj?.[key];
    if (value !== undefined && value !== null && value !== "") return value;
  }
  return "-";
}
function cglLookupItems(lookupResponse, selectedIds) {
  const records = Array.isArray(lookupResponse) ? lookupResponse :
    (Array.isArray(lookupResponse?.data) ? lookupResponse.data :
    (Array.isArray(lookupResponse?.items) ? lookupResponse.items :
    (Array.isArray(lookupResponse?.results) ? lookupResponse.results : [])));
  const ids = Array.isArray(selectedIds) ? selectedIds : [];
  const byId = new Map(records.map(item => [
    String(item.id ?? item.Id ?? item.clauseId ?? item.ClauseId ?? item.specialRequirementId ?? item.SpecialRequirementId ?? item.value ?? ""), item
  ]));
  return ids.map(id => {
    const item = byId.get(String(id));
    if (!item) return `ID ${id}`;
    return String(item.itemText ?? item.ItemText ?? item.description ?? item.Description ?? item.clauseName ?? item.ClauseName ?? item.specialRequirementName ?? item.SpecialRequirementName ?? item.name ?? item.Name ?? item.text ?? item.Text ?? item.value ?? item.Value ?? `ID ${id}`);
  });
}
function cglDisplayList(values) {
  return Array.isArray(values) && values.length ? values.join("\n") : "-";
}
function renderCglAnnexure(detail) {
  const rows = detail.locations || detail.Locations || detail.annexure || detail.Annexure || detail.annexureItems || detail.AnnexureItems || [];
  document.getElementById("cglAnnexureBlock")?.remove();
  if (!Array.isArray(rows) || rows.length === 0) return;

  const host = document.getElementById("productResponseRows")?.closest("table");
  if (!host) return;
  const n = value => Number(value ?? 0) || 0;
  const fmt = value => value === null || value === undefined || value === "" ? "-" : Number(value).toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const totalMw = rows.reduce((sum, x) => sum + n(cglValue(x,"mwAc","MWAC","mwAC")) , 0);
  const totalLimit = rows.reduce((sum, x) => sum + n(cglValue(x,"limitInCr","LimitInCr","limit","Limit","limitRs")), 0);
  const totalTurnover = rows.reduce((sum, x) => sum + n(cglValue(x,"annualTurnoverInCr","AnnualTurnoverInCr","annualTurnover","AnnualTurnover","turnover")), 0);
  const block = document.createElement("div");
  block.id = "cglAnnexureBlock";
  block.className = "table-wrap";
  block.style.marginTop = "18px";
  block.innerHTML = `
    <h3 style="margin:16px 0 10px">CGL Annexure</h3>
    <table class="table">
      <thead><tr>
        <th>Type of plant</th><th>Ops / Project</th><th>Entity</th><th>SPV Name</th>
        <th>Location</th><th>Site</th><th>MW-AC</th><th>Limit (Rs.)</th><th>Annual Turnover (Rs.)</th>
      </tr></thead>
      <tbody>${rows.map(x => {
        const entity = cglValue(x,"entityName","EntityName","entity","Entity");
        const spv = cglValue(x,"spvName","SPVName") !== "-" ? cglValue(x,"spvName","SPVName") : entity;
        return `<tr>
        <td>${esc(cglValue(x,"typeOfPlant","TypeOfPlant","plantType"))}</td>
        <td>${esc(cglValue(x,"opsProject","OpsProject","operationsProject"))}</td>
        <td>${esc(entity)}</td>
        <td>${esc(spv)}</td>
        <td>${esc(cglValue(x,"location","Location"))}</td>
        <td>${esc(cglValue(x,"site","Site"))}</td>
        <td class="number">${esc(fmt(cglValue(x,"mwAc","MWAC","mwAC")))}</td>
        <td class="number">${esc(fmt(cglValue(x,"limitInCr","LimitInCr","limit","Limit","limitRs")))}</td>
        <td class="number">${esc(fmt(cglValue(x,"annualTurnoverInCr","AnnualTurnoverInCr","annualTurnover","AnnualTurnover","turnover")))}</td>
      </tr>`;
      }).join("")}</tbody>
      <tfoot><tr class="total-row"><td colspan="6"><strong>TOTAL</strong></td>
        <td class="number"><strong>${esc(fmt(totalMw))}</strong></td>
        <td class="number"><strong>${esc(fmt(totalLimit))}</strong></td>
        <td class="number"><strong>${esc(fmt(totalTurnover))}</strong></td>
      </tr></tfoot>
    </table>`;
  host.insertAdjacentElement("afterend", block);
}

async function openRfq(id){
 const r=rfqRecords.find(x=>x.id===id);if(!r)return;
 if(r.product==="IAR"){
  document.getElementById("rfqNo").textContent=r.id;document.getElementById("customerName").textContent=r.customer;switchView("rfqDetail");return;
 }
 document.getElementById("productFormTitle").textContent=`RFQ Details – ${r.product}`;
 document.getElementById("productRfqNo").textContent=r.quoteNumber || r.id;document.getElementById("productCustomer").textContent=r.customer;document.getElementById("productName").textContent=r.product;document.getElementById("productStatus").textContent=r.status;
 document.getElementById("productResponseHeading").textContent=`${r.product} – Insurance Company Response`;
 let detail = r.cglDetails || r.cgl || r.details || r;
 if (String(r.product).toUpperCase()==="CGL" && !r.cglDetails && !r.cgl && !r.details) {
   const loginId = sessionStorage.getItem("loginId");
   const token = sessionStorage.getItem("authToken");
   const quoteId = r.quoteId || r.id;
   const detailUrl = r.quotationId
     ? `/api/cgl/quotes/${encodeURIComponent(quoteId)}?quotationId=${encodeURIComponent(r.quotationId)}`
     : `/api/cgl/quotes/${encodeURIComponent(quoteId)}`;
   try {
     const detailResponse = await fetch(detailUrl, { method:"GET", headers:{
       "Accept":"application/json",
       ...(token ? {"Authorization":`Bearer ${token}`} : {}),
       ...(loginId ? {"X-Login-Id":loginId} : {})
     }});
     if (!detailResponse.ok) throw new Error(`CGL detail API HTTP ${detailResponse.status}`);
     detail = await detailResponse.json();
   } catch (e) {
     console.error("CGL quote detail fetch failed:", e);
     showMessage(`CGL details could not be loaded: ${e.message}`);
   }
 }
 if (String(r.product).toUpperCase()==="CGL") {
   let clauseValues = [];
   let specialRequirementValues = [];
   try {
     const loginId = sessionStorage.getItem("loginId");
     const token = sessionStorage.getItem("authToken");
     const lookupHeaders = {
       "Accept":"application/json",
       ...(token ? {"Authorization":`Bearer ${token}`} : {}),
       ...(loginId ? {"X-Login-Id":loginId} : {})
     };
     const [clauseResponse, requirementResponse] = await Promise.all([
       fetch("/api/cgl/lookups/clauses?type=Clause", { headers: lookupHeaders }),
       fetch("/api/cgl/lookups/clauses?type=SpecialRequirement", { headers: lookupHeaders })
     ]);
     if (!clauseResponse.ok) throw new Error(`Clause lookup API HTTP ${clauseResponse.status}`);
     if (!requirementResponse.ok) throw new Error(`Special Requirement lookup API HTTP ${requirementResponse.status}`);
     const [clauseLookup, requirementLookup] = await Promise.all([
       clauseResponse.json(), requirementResponse.json()
     ]);
     clauseValues = cglLookupItems(clauseLookup, detail.clauseIds ?? detail.ClauseIds ?? []);
     specialRequirementValues = cglLookupItems(requirementLookup, detail.specialRequirementIds ?? detail.SpecialRequirementIds ?? []);
   } catch (lookupError) {
     console.error("CGL clause/special requirement lookup failed:", lookupError);
     clauseValues = (detail.clauseIds ?? detail.ClauseIds ?? []).map(id => `ID ${id}`);
     specialRequirementValues = (detail.specialRequirementIds ?? detail.SpecialRequirementIds ?? []).map(id => `ID ${id}`);
   }
   const fields=[
     ["Insured",cglValue(detail,"insured","Insured","insuredName")],
     ["Occupancy",cglValue(detail,"occupancy","Occupancy")],
     ["Limit",cglValue(detail,"limit","Limit","limitDescription")],
     ["Turnover (Values in Rs.)",cglValue(detail,"turnover","Turnover","annualTurnover")],
     ["Paid-up capital (Values in Rs.)",cglValue(detail,"paidUpCapital","PaidUpCapital","paid_up_capital")],
     ["Territory",cglValue(detail,"territory","Territory")],
     ["Clauses",cglDisplayList(clauseValues)],
     ["Special Requirement",cglDisplayList(specialRequirementValues)],
     ["Notes",cglValue(detail,"notes","Notes")]
   ];
   document.getElementById("productResponseRows").innerHTML=fields.map((f,i)=>`<tr><td>${i+1}</td><td><strong>${esc(f[0])}</strong></td><td>${esc(f[1])}</td>${responseCells("product"+r.id.replace(/[^a-zA-Z0-9]/g,""),i)}</tr>`).join("");
   renderCglAnnexure(detail);
 } else {
   document.getElementById("cglAnnexureBlock")?.remove();
   const fields=[["Customer / Insured Name",r.customer],["Product",r.product],["Policy Period",r.period],["Sum Insured",r.sumInsured],["Coverage / Description",r.description]];
   document.getElementById("productResponseRows").innerHTML=fields.map((f,i)=>`<tr><td>${i+1}</td><td><strong>${esc(f[0])}</strong></td><td>${esc(f[1])}</td>${responseCells("product"+r.id.replace(/[^a-zA-Z0-9]/g,""),i)}</tr>`).join("");
 }
 switchView("product");
}

document.getElementById("rfqSearch")?.addEventListener("input",renderRfqList);
document.getElementById("productFilter")?.addEventListener("change",renderRfqList);
document.getElementById("rfqStatusFilter")?.addEventListener("change",renderRfqList);
document.getElementById("clearRfqFilters")?.addEventListener("click",()=>{document.getElementById("rfqSearch").value="";document.getElementById("productFilter").value="";document.getElementById("rfqStatusFilter").value="";renderRfqList();});
document.getElementById("backToRfqListBtn")?.addEventListener("click",()=>switchView("rfq"));
document.getElementById("productDraftBtn")?.addEventListener("click",()=>showMessage("Demo only: connect the product-specific Save Draft API."));
document.getElementById("productSubmitBtn")?.addEventListener("click",()=>{if(!document.getElementById("productOverallRemark").value.trim()){document.getElementById("productOverallRemark").focus();showMessage("Please enter the Overall Remark before submitting.");return;}showMessage("Demo only: connect the backend API to submit this product response to Adani Portal.");});


// Header actions
document.getElementById("notificationBtn")?.addEventListener("click", () => {
  showMessage("No new notifications. Connect the portal notification API to show live alerts.");
});
document.getElementById("menuToggle")?.addEventListener("click", () => {
  document.querySelector(".sidebar")?.classList.toggle("sidebar-collapsed");
});


// Load assigned RFQs when the portal page initializes.
document.addEventListener("DOMContentLoaded", loadRfqRecords);
