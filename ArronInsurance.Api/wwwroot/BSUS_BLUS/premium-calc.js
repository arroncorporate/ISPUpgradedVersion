// BLUS and BSUS share the same quotation workflow and legacy tables.
document.addEventListener('DOMContentLoaded', () => {
  const policy = document.getElementById('PolicyType');
  const productId = document.getElementById('PolicyProductId');
  const hiddenProduct = document.getElementById('ProductId');
  const title = document.getElementById('policyTitle');
  const policyTypeDisplay = document.getElementById('policyTypeDisplay');
  const info = new URLSearchParams(window.location.search).get('Info') || new URLSearchParams(window.location.search).get('info');
  if (policy && (info === '64' || info === '65')) {
    policy.value = info === '64' ? 'BLUS' : 'BSUS';
    if (policyTypeDisplay) policyTypeDisplay.value = policy.value;
    if (productId) productId.value = info;
    if (hiddenProduct) hiddenProduct.value = info;
    if (title) title.textContent = info === '64'
      ? 'BHARAT LAGHU UDYAM SURAKSHA POLICY (BLUS)'
      : 'BHARAT SOOKSHMA UDYAM SURAKSHA POLICY (BSUS)';
  }
  const syncPolicy = () => {
    const option = policy?.selectedOptions?.[0];
    const id = option?.dataset?.productId || (policy?.value === 'BLUS' ? '64' : '65');
    if (productId) productId.value = id;
    if (hiddenProduct) hiddenProduct.value = id;
    document.body.dataset.policyType = policy?.value || 'BSUS';
    if (title) title.textContent = policy?.value === 'BLUS'
      ? 'BHARAT LAGHU UDYAM SURAKSHA POLICY (BLUS)'
      : 'BHARAT SOOKSHMA UDYAM SURAKSHA POLICY (BSUS)';
    if (policyTypeDisplay) policyTypeDisplay.value = policy?.value === 'BLUS' ? 'BLUS' : 'BSUS';
  };
  policy?.addEventListener('change', syncPolicy);
  syncPolicy();
  policy?.addEventListener('change', () => {
    const type = policy.value === 'BLUS' ? 'BLUS' : 'BSUS';
    const id = type === 'BLUS' ? '64' : '65';
    const productId = document.getElementById('PolicyProductId');
    const hiddenProduct = document.getElementById('ProductId');
    if (productId) productId.value = id;
    if (hiddenProduct) hiddenProduct.value = id;
  });
});
/* Fire Industrial Premium Calculator
 * Structure follows IAR/iar-premium-calc.js (jQuery + Select2).
 * Root-cause fixes vs. the previous file:
 *  1. The old script called $("addLocation"), $("addClaim"), $("StateId"), $("BuildingTypeId"), $("DistrictId")
 *     which do not exist in PremiumCalc.html -> TypeError at load -> load() never ran -> no dropdown was filled
 *     and no validation was bound.
 *  2. Select2 fires jQuery "change" events; native addEventListener("change") handlers never ran.
 *  3. loadCompanyCodes() was declared twice and listeners were attached twice.
 */
(function ($) {
  "use strict";

  const MAX_LOCATIONS = 25;
  const CONTACT_REQUIRED = true;            // set false to make Email / Mobile optional (format still validated)
  const EQ_ZONES = ["I", "II", "III", "IV", "V"];
  const API = "/api/bsus-blus";
  const PRINT_PAGE = "/BSUS_BLUS/GenerateSlip.html";
  const MATERIAL_DEFAULTS = {
    locBuildingDescription: "Building including Plinth & Foundation, Compound Wall, Gate, Internal Roads, Drainage System etc and such other civil work including underground tanks in the premises and all other civil structures situated under the premises etc.",
    locPlantDescription: "Plant & Machinery including Solar Panels, Electrical Installations, Pipes and cables and the Pipes/Cables outside the Premises connected to the Premises. Including P&M at underground tanks.",
    locStockDescription: "Stock of Every Description including Stock & Stock in Process, FG, WIP, RM, PM, Spares, Stores, Consumables, Conventional and Non conventional Fuels etc.",
    locFurnitureDescription: "Furniture and Fixtures, Electrical/Electronic Equipments, Office Equipments including computers and all other miscellaneous contents etc.",
    locOtherDescription: "Other Contents (Pipes and cables and the Pipes/Cables outside the Premises connected to the Premises etc)"
  };

  let model = {};
  let locations = [];
  let claims = [];
  let extraDescriptions = [];
  let addons = [];
  let claimYears = [];
  let editIndex = -1;
  let savedEntityName = "";
  let savedCompanyCodes = [];
  // SME lookups (Fire_SME_PremiumCalc): category, standard / additional coverages, clauses
  let smeLookups = { Categories: [], StandardCoverages: [], AdditionalCoverages: [], StandardClauses: [], AddonClauses: [] };
  let defaultOccupancies = [];
  let categoryRate = null;   // rate row of the category + occupancy currently selected in the location form
  const STORAGE_CATEGORY = "Storage Risks Outside the Compound of Industrial / Manufacturing Risks";

  const params = new URLSearchParams(location.search);
  const qp = (...names) => { for (const [k, v] of params) if (v && names.some(x => x.toLowerCase() === k.toLowerCase())) return v; return ""; };
  let quotationId = Number(qp("quotationId") || 0);
  let quoteId = Number(qp("quoteId") || 0);
  let productId = Number(qp("productId", "Info") || 0);
  const urlProductId = productId === 64 || productId === 65 ? productId : 0;

  /* ------------------------------------------------------------------ helpers */
  const $id = id => $("#" + id);
  const val = id => $id(id).val();
  const setVal = (id, v) => { const el = $id(id); if (el.length && v !== undefined && v !== null) el.val(v); };
  const isChecked = id => $id(id).is(":checked");
  const txt = (id, v) => $id(id).text(v ?? "");
  const n = v => (v === null || v === undefined || v === "") ? 0 : (parseFloat(String(v).replace(/,/g, "")) || 0);
  const r2 = v => Math.round((n(v) + Number.EPSILON) * 100) / 100;
  const fmt = v => n(v).toFixed(2);
  const indian = v => new Intl.NumberFormat("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(n(v));
  const plural = (c, w) => `${c} ${w}${c === 1 ? "" : "s"}`;
  const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const stripCode = t => String(t || "").replace(/\s*\([^)]*\)\s*$/, "").trim();
  const categoryName = id => { const c = (smeLookups.Categories || []).find(x => String(x.Value) === String(id ?? "")); return c ? String(c.Text).trim() : ""; };
  const isStorageCategory = () => categoryName(val("locCategory")) === STORAGE_CATEGORY;
  const MATERIAL_CONTROLS = [
    ["locBuildingChk", "locBuildingDescription", "locBuildingAmount"],
    ["locPlantChk", "locPlantDescription", "locPlantAmount"],
    ["locStockChk", "locStockDescription", "locStockAmount"],
    ["locFurnitureChk", "locFurnitureDescription", "locFurnitureAmount"],
    ["locOtherChk", "locOtherDescription", "locOtherAmount"]
  ];
  function syncMaterialControl(checkboxId) {
    const row = MATERIAL_CONTROLS.find(x => x[0] === checkboxId);
    if (!row) return;
    const enabled = isChecked(row[0]);
    $id(row[1]).prop("disabled", !enabled);
    $id(row[2]).prop("disabled", !enabled);
  }
  function syncMaterialControls() { MATERIAL_CONTROLS.forEach(x => syncMaterialControl(x[0])); }

  function normalizeKeys(v) {
    if (Array.isArray(v)) return v.map(normalizeKeys);
    if (v && typeof v === "object") {
      const o = {};
      Object.entries(v).forEach(([k, x]) => { o[k ? k[0].toUpperCase() + k.slice(1) : k] = normalizeKeys(x); });
      return o;
    }
    return v;
  }
  function authHeaders(json) {
    const token = sessionStorage.getItem("authToken") || localStorage.getItem("authToken") || "";
    const loginId = sessionStorage.getItem("loginId") || sessionStorage.getItem("OTPUserID") || "";
    const locationId = sessionStorage.getItem("LocationID") || sessionStorage.getItem("locationID") || sessionStorage.getItem("locationId") ||
      localStorage.getItem("LocationID") || localStorage.getItem("locationID") || localStorage.getItem("locationId") || "";
    return {
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...(loginId ? { "X-Login-Id": loginId } : {}),
      ...(locationId ? { "X-Location-Id": locationId } : {}),
      ...(json ? { "Content-Type": "application/json" } : {})
    };
  }
  async function request(url, options = {}) {
    const res = await fetch(url, { ...options, headers: { ...authHeaders(!!options.body), ...(options.headers || {}) } });
    if (!res.ok) {
      let msg = `Request failed (${res.status})`;
      try { const d = await res.json(); msg = d.detail || d.message || d.title || msg; } catch (_) { }
      throw new Error(msg);
    }
    return res.status === 204 ? null : res.json();
  }
  function notice(message, type = "info") {
    const el = $id("notice");
    el.text(message).attr("class", `notice ${type}`).prop("hidden", false);
    el[0].scrollIntoView({ behavior: "smooth", block: "nearest" });
  }
  // Lookup rows may arrive as {value,text} (IAR) or {Value,Text} (normalised) or SP column names.
  function rows(list) {
    return (Array.isArray(list) ? list : []).map(x => ({
      Value: String(x.Value ?? x.value ?? x.PK_CompanyID ?? x.PK_StateID ?? x.PK_DistrictId ?? x.util_descriptionId ?? x.fire_ClauseId ?? x.Id ?? ""),
      Text: String(x.Text ?? x.text ?? x.CompanyName ?? x.Statename ?? x.DistrictName ?? x.util_description ?? x.fire_ClauseName ?? x.Name ?? "")
    })).filter(x => x.Value !== "" || x.Text !== "");
  }
  function fillSelect(id, list, placeholder, selected) {
    const $s = $id(id);
    $s.empty().append(new Option(placeholder || "Select", ""));
    rows(list).forEach(r => $s.append(new Option(r.Text, r.Value)));
    if (selected !== undefined && selected !== null && String(selected) !== "" && String(selected) !== "0") $s.val(String(selected));
    $s.trigger("change.select2");
  }
  function ensureOption(id, value, text) {
    const $s = $id(id);
    if (value === undefined || value === null || value === "") { $s.val("").trigger("change.select2"); return; }
    const w = String(value);
    if (!$s.find("option").filter(function () { return this.value === w; }).length) $s.append(new Option(text || w, w));
    $s.val(w).trigger("change.select2");
  }
  function addDays(value, days) {
    const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value || "");
    if (!m) return "";
    const d = new Date(Date.UTC(+m[1], +m[2] - 1, +m[3]));
    d.setUTCDate(d.getUTCDate() + days);
    return `${d.getUTCFullYear()}-${String(d.getUTCMonth() + 1).padStart(2, "0")}-${String(d.getUTCDate()).padStart(2, "0")}`;
  }

  /* ------------------------------------------------------------------ select2 */
  function initSelect2() {
    if (!$.fn.select2) return;
    $("#ddlListedEntityMaster,#InsuranceCompanyId,#locCompany,#locCategory,#locStorageType,#locOccupancy,#locState,#locDistrict,#claimCompany")
      .select2({ width: "100%" });
    $("#ddlListedCompanyCode").select2({ width: "100%", closeOnSelect: false, placeholder: "Select company code(s)" });
  }

  /* ------------------------------------------------------------------ contact validation (Email / Mobile) */
  function validateContact(show) {
    const email = String(val("Email") || "").trim();
    const mobile = String(val("Mobile") || "").trim();
    const emailOk = email ? /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email) : !CONTACT_REQUIRED;
    const mobileOk = mobile ? /^[6-9]\d{9}$/.test(mobile) : !CONTACT_REQUIRED;
    const emailMsg = emailOk ? "" : (email ? "Please enter a valid Email Address." : "Email Address is required.");
    const mobileMsg = mobileOk ? "" : (mobile ? "Enter a valid 10-digit Mobile Number starting with 6-9." : "Mobile Number is required.");
    $id("EmailError").text(emailMsg); $id("Email").toggleClass("is-invalid", !!emailMsg);
    $id("MobileError").text(mobileMsg); $id("Mobile").toggleClass("is-invalid", !!mobileMsg);
    if (show && (emailMsg || mobileMsg)) {
      notice(emailMsg || mobileMsg, "error");
      $id(emailMsg ? "Email" : "Mobile").trigger("focus");
    }
    return emailOk && mobileOk;
  }
  function bindContactValidation() {
    $id("Email").on("input blur", () => validateContact(false));
    $id("Mobile").on("input", function () { this.value = this.value.replace(/\D/g, "").slice(0, 10); validateContact(false); })
      .on("blur", () => validateContact(false));
  }

  /* ------------------------------------------------------------------ Entity -> Company code -> Insured name */
  async function loadEntities() {
    const data = normalizeKeys(await request("/api/iar/premium-calc"));
    fillSelect("ddlListedEntityMaster", data.Entities, "Select entity");
    if (savedEntityName) {
      const match = $("#ddlListedEntityMaster option").filter(function () {
        return this.text.trim().toLowerCase() === savedEntityName.trim().toLowerCase();
      }).first();
      if (match.length) {
        $id("ddlListedEntityMaster").val(match.val()).trigger("change.select2");
        setVal("EntityId", match.val());
        await loadCompanyCodes(match.val(), savedCompanyCodes);
      }
    }
  }
  async function loadCompanyCodes(entityId, selected) {
    const $c = $id("ddlListedCompanyCode");
    $c.empty();
    setVal("SelectedCompanyCodes", "");
    setVal("EntityName", $("#ddlListedEntityMaster option:selected").text() === "Select entity" ? "" : $("#ddlListedEntityMaster option:selected").text());
    setVal("EntityId", entityId || "");
    if (!entityId || entityId === "0") { $c.trigger("change"); return; }
    const base = $id("ddlListedEntityMaster").data("companyCodeUrl") || "/api/iar/company-codes";
    const list = rows(await request(`${base.replace(/\/$/, "")}/${encodeURIComponent(entityId)}`));
    const wanted = (selected || []).map(String);
    list.forEach(r => $c.append(new Option(r.Text, r.Value, false, wanted.includes(r.Value))));
    $c.trigger("change");
  }
  function onCompanyCodesChanged() {
    const $c = $id("ddlListedCompanyCode");
    const selected = $c.val() || [];
    setVal("SelectedCompanyCodes", selected.join(","));
    const names = [];
    $c.find("option:selected").each(function () { const nm = stripCode(this.text); if (nm && !names.includes(nm)) names.push(nm); });
    setVal("InsuredName", names.join(", "));
    syncCompanyDropdowns(names);
  }
  // selected company codes feed the "Company Name" dropdown of the location form and the claim form
  function syncCompanyDropdowns(names) {
    ["locCompany", "claimCompany"].forEach(id => {
      const $s = $id(id), cur = $s.val();
      $s.empty().append(new Option("Select company", ""));
      names.forEach(nm => $s.append(new Option(nm, nm)));
      if (cur && $s.find("option").filter(function () { return this.value === cur; }).length) $s.val(cur);
      else if (names.length === 1) $s.val(names[0]);
      $s.trigger("change.select2");
    });
  }

  /* ------------------------------------------------------------------ location calculation */
  function ctx() {
    return { gst: n(val("ServiceTaxRate")), floterOn: isChecked("IsFloterPremium"), floterRate: n(val("FloterRate")), kc: n(val("KcLoadRate")) };
  }
  function calcLoc(l, c) {
    const si = (l.BuildingSelected === false ? 0 : n(l.BuildingAmount)) +
      (l.PlantAndMachinerySelected === false ? 0 : n(l.PlantAndMachineryAmount)) +
      (l.StockAndProcessSelected === false ? 0 : n(l.StockAndProcessAmount)) +
      (l.FurnitureSelected === false ? 0 : n(l.FurnitureAmount)) +
      (l.OtherContentsSelected === false ? 0 : n(l.OtherContentsAmount)) +
      (l.OtherContents || []).reduce((s, x) => s + n(x.Amount), 0);
    const afterRate = n(l.RiskRate) * (1 - n(l.Discount) / 100);
    l.TotalSumInsured = r2(si);
    l.RiskPremium = r2(si * n(l.RiskRate) / 100);
    l.AfterDiscountRate = Math.round(afterRate * 1000) / 1000;
    l.AfterDiscountPremium = r2(si * afterRate / 100);
    l.DiscountPremium = r2(l.RiskPremium - l.AfterDiscountPremium);
    l.EarthquakeAmount = l.Earthquake ? r2(si) : 0;
    l.EarthquakePremium = l.Earthquake ? r2(si * n(l.EarthquakeRate) / 100 * (1 - n(l.EarthquakeDiscount) / 100)) : 0;
    l.StfiAmount = l.Stfi ? r2(si) : 0;
    l.StfiPremium = l.Stfi ? r2(si * n(l.StfiRate) / 100 * (1 - n(l.StfiDiscount) / 100)) : 0;
    l.FlopPremium = l.Flop ? r2(n(l.Agp) * n(l.FlopRate) / 100) : 0;
    l.FlopServiceTax = r2(l.FlopPremium * c.gst / 100);
    l.FlopGrossPremium = r2(l.FlopPremium + l.FlopServiceTax);
    l.NetPremium = r2(l.AfterDiscountPremium + l.EarthquakePremium + l.StfiPremium + l.FlopPremium);
    l.FloterRate = c.floterOn ? c.floterRate : 0;
    l.FloterPremium = c.floterOn ? r2(si * c.floterRate / 100) : 0;
    l.KcLoadRate = c.kc;
    l.KcLoadPremium = r2(l.NetPremium * c.kc / 100);
    l.GrossPremium = r2(l.NetPremium + l.FloterPremium + l.KcLoadPremium);
    l.ServiceTaxRate = c.gst;
    l.ServiceTax = r2(l.GrossPremium * c.gst / 100);
    l.PayablePremium = r2(l.GrossPremium + l.ServiceTax);
    return l;
  }
  // Rate inputs show the NET rate (base rate after discount); the base rate is kept in data("base").
  const baseOf = id => { const b = $id(id).data("base"); return b === undefined ? n(val(id)) : n(b); };
  const netRate = (base, disc) => n(base) * (1 - Math.min(100, Math.max(0, n(disc))) / 100);
  function setBaseRate(rateId, discId, base) { $id(rateId).data("base", n(base)); $id(rateId).val(netRate(base, val(discId)).toFixed(3)); }
  const syncFlopRate = () => setVal("locFlopRate", (baseOf("locRiskRate") + baseOf("locEqRate") + baseOf("locStRate")).toFixed(3));
  function readLocationForm() {
    const stateText = $("#locState option:selected").text(), distText = $("#locDistrict option:selected").text();
    return {
      LocationNo: parseInt(val("locNo") || "1", 10),
      InsuredName: val("locCompany") || "",
      FireProductId: n(val("locCategory")) || null,
      CategoryName: val("locCategory") ? $("#locCategory option:selected").text() : "",
      StorageType: isStorageCategory() ? (val("locStorageType") || "") : "",
      OccupancyId: n(val("locOccupancy")),
      Occupancy: val("locOccupancy") ? $("#locOccupancy option:selected").text() : "",
      CountryId: 1,
      StateId: n(val("locState")), StateName: val("locState") ? stateText : "",
      DistrictId: n(val("locDistrict")), DistrictName: val("locDistrict") ? distText : "",
      Zone: val("locZone") || "",
      BuildingDescription: val("locBuildingDescription") || "", BuildingAmount: n(val("locBuildingAmount")), BuildingSelected: isChecked("locBuildingChk"),
      PlantAndMachineryDescription: val("locPlantDescription") || "", PlantAndMachineryAmount: n(val("locPlantAmount")), PlantAndMachinerySelected: isChecked("locPlantChk"),
      StockAndProcessDescription: val("locStockDescription") || "", StockAndProcessAmount: n(val("locStockAmount")), StockAndProcessSelected: isChecked("locStockChk"),
      FurnitureDescription: val("locFurnitureDescription") || "", FurnitureAmount: n(val("locFurnitureAmount")), FurnitureSelected: isChecked("locFurnitureChk"),
      OtherContentsDescription: val("locOtherDescription") || "", OtherContentsAmount: n(val("locOtherAmount")), OtherContentsSelected: isChecked("locOtherChk"),
      OtherContents: $("#otherContentsRows .other-content-row").map(function () { return { Description: $(this).find(".other-description").val() || "", Amount: n($(this).find(".other-amount").val()) }; }).get(),
      ExcessDeductible: val("locExcessDeductible") || "",
      Conditions: $("#conditionRows .condition-row").map(function () { return $(this).find(".condition-text").val() || ""; }).get(),
      RiskRate: baseOf("locRiskRate"), Discount: n(val("locDiscount")),
      Earthquake: isChecked("locEqChk"), EarthquakeRate: baseOf("locEqRate"), EarthquakeDiscount: n(val("locEqDisc")),
      Stfi: isChecked("locStChk"), StfiRate: baseOf("locStRate"), StfiDiscount: n(val("locStDisc")),
      Flop: isChecked("locFlopChk"), Agp: n(val("locAgp")), FlopRate: n(val("locFlopRate")),
      Process: val("locProcess") || "0", Period: parseInt(val("locPeriod") || "0", 10) || 0
    };
  }
  function recalcLocationForm() {
    const l = calcLoc(readLocationForm(), ctx());
    txt("locTotalSI", indian(l.TotalSumInsured)); txt("locTotalSI2", indian(l.TotalSumInsured)); txt("locFirePrem", indian(l.RiskPremium));
    txt("locAfterRate", l.AfterDiscountRate.toFixed(3)); txt("locAfterPrem", indian(l.AfterDiscountPremium));
    txt("locEqAmt", indian(l.EarthquakeAmount)); txt("locEqPrem", indian(l.EarthquakePremium));
    txt("locStAmt", indian(l.StfiAmount)); txt("locStPrem", indian(l.StfiPremium));
    txt("locFlopPrem", indian(l.FlopPremium));
    txt("locEqEff", l.Earthquake && n(l.EarthquakeDiscount) > 0 ? `Base rate ${n(l.EarthquakeRate).toFixed(3)}` : "");
    txt("locStEff", l.Stfi && n(l.StfiDiscount) > 0 ? `Base rate ${n(l.StfiRate).toFixed(3)}` : "");
    txt("locNet", indian(l.NetPremium)); txt("locFloter", indian(l.FloterPremium)); txt("locKc", indian(l.KcLoadPremium));
    txt("locGross", indian(l.GrossPremium)); txt("locGst", indian(l.ServiceTax)); txt("locPayable", indian(l.PayablePremium));
    $id("locFlopFields").toggleClass("is-off", !l.Flop);
    return l;
  }

  /* ------------------------------------------------------------------ header aggregation (mirrors server Recalculate) */
  function recalcHeader(skipId) {
    const c = ctx();
    locations.forEach(l => calcLoc(l, c));
    const sum = f => locations.reduce((s, l) => s + n(l[f]), 0);
    const extras = extraDescriptions.reduce((s, x) => s + n(x.Amount), 0);
    const locSI = sum("TotalSumInsured"), totalSI = locSI + extras;
    const riskP = sum("RiskPremium"), afterP = sum("AfterDiscountPremium");
    const fire = afterP + (locSI > 0 ? extras * afterP / locSI : 0);
    const part = (amtF, premF, rateF, discF) => {
      const amt = sum(amtF), prem = sum(premF);
      const gross = locations.reduce((s, l) => s + n(l[amtF]) * n(l[rateF]) / 100, 0);
            const extraAmt = amt > 0 ? extras : 0;
      return { amount: amt + extraAmt, premium: prem + (amt > 0 ? extras * prem / amt : 0), rate: amt > 0 ? prem / amt * 100 : 0, disc: gross > 0 ? (1 - prem / gross) * 100 : 0 };
    };
    const eq = part("EarthquakeAmount", "EarthquakePremium", "EarthquakeRate");
    const st = part("StfiAmount", "StfiPremium", "StfiRate");
    const flop = sum("FlopPremium"), agp = sum("Agp");
    const addonsP = addons.reduce((s, a) => s + (a.Selected ? n(a.Amount) * n(a.Rate) / 100 : 0), 0);
    const net = fire + eq.premium + st.premium + flop + addonsP;
    const floter = c.floterOn ? totalSI * c.floterRate / 100 : 0;
    const kc = net * c.kc / 100, gross = net + floter + kc, tax = gross * c.gst / 100;
    const effRate = totalSI > 0 ? (riskP + (locSI > 0 ? extras * riskP / locSI : 0)) / totalSI * 100 : 0;
    const afterRate = totalSI > 0 ? fire / totalSI * 100 : 0;
    const out = {
      TotalSumInsured: totalSI, BuildingRate: effRate, OdDiscount: effRate > 0 ? (effRate - afterRate) / effRate * 100 : 0,
      DiscountAmount: effRate - afterRate, RateAfterDiscount: afterRate, TotalFirePremium: fire,
      EarthquakeAmount: eq.amount, EarthquakeDiscount: eq.disc, EarthquakeRate: eq.rate, EarthquakePremium: eq.premium,
      StfiAmount: st.amount, StfiDiscount: st.disc, StfiRate: st.rate, StfiPremium: st.premium,
      Agp: agp, FlopRate: agp > 0 ? flop / agp * 100 : 0, FlopPremium: flop,
      NetPremium: net, FloterPremium: floter, KcLoadPremium: kc, GrossNetPremium: gross, ServiceTax: tax, PremiumPayable: gross + tax
    };
    Object.entries(out).forEach(([k, v]) => k !== skipId && setVal(k, k.endsWith("Rate") || k.endsWith("Discount") ? n(v).toFixed(3) : fmt(v)));
    addons.forEach((a, i) => { a.Premium = a.Selected ? r2(n(a.Amount) * n(a.Rate) / 100) : 0; $(`[data-addon-premium="${i}"]`).text(fmt(a.Premium)); });
    renderLocations(true);
    refreshAutoClauses();
  }

  /* ------------------------------------------------------------------ location form */
  function ensureLocationNumbers() {
    const $s = $id("locNo").empty();
    for (let i = 1; i <= MAX_LOCATIONS; i++) $s.append(new Option(String(i), String(i)));
  }
  function updateLocationCount() {
    txt("locationCountTop", `${Math.max(editIndex >= 0 ? editIndex + 1 : locations.length + 1, 1)} of ${MAX_LOCATIONS}`);
    txt("locationCount", plural(locations.length, "Location"));
  }
  function clearLocationForm() {
    editIndex = -1;
    $id("locNo").val(String(Math.min(locations.length + 1, MAX_LOCATIONS)));
    const cur = $id("locCompany").find("option").length === 2 ? $id("locCompany").find("option").eq(1).val() : "";
    $id("locCompany").val(cur).trigger("change.select2");
    categoryRate = null;
    $("#locCategory,#locStorageType").val("").trigger("change.select2");
    $id("locStorageTypeField").hide();
    fillSelect("locOccupancy", defaultOccupancies, "Select occupancy");
    $("#locOccupancy,#locState").val("").trigger("change.select2");
    $id("locDistrict").empty().append(new Option("Select district", "")).trigger("change.select2");
    $id("locZone").val("");
    Object.entries(MATERIAL_DEFAULTS).forEach(([id, description]) => setVal(id, description));
    $("#locBuildingChk,#locPlantChk,#locStockChk,#locFurnitureChk,#locOtherChk").prop("checked", false);
    syncMaterialControls();
    renderOtherContents([]); renderConditions([]);
    setVal("locExcessDeductible", document.body.dataset.policyType === "BSUS" ? "Rs. 5000/- for each claim" : "5% of claim amount subject to minimum of Rs. 10000/- for each and every loss.");
    ["locBuildingAmount", "locPlantAmount", "locStockAmount", "locFurnitureAmount", "locOtherAmount", "locRiskRate", "locDiscount", "locEqRate", "locEqDisc", "locStRate", "locStDisc", "locAgp", "locFlopRate", "locPeriod"].forEach(i => setVal(i, "0"));
    setVal("locProcess", "0");
    $("#locRiskRate,#locEqRate,#locStRate").data("base", 0);
    $("#locEqChk,#locStChk").prop("checked", true); $id("locFlopChk").prop("checked", false);
    $id("locMessage").text("");
    updateLocationCount(); recalcLocationForm();
  }
  function renderOtherContents(items) {
    const $rows = $id("otherContentsRows").empty();
    (items || []).forEach(x => $rows.append(`<div class="other-content-row"><textarea class="other-description" placeholder="Other Contents (description)">${esc(x.Description || "")}</textarea><input class="other-amount" type="number" min="0" step="0.01" value="${n(x.Amount)}"><button type="button" class="remove-content-btn" title="Remove">−</button></div>`));
  }
  function renderConditions(items) {
    const $rows = $id("conditionRows").empty();
    (items && items.length ? items : [""]).forEach(x => $rows.append(`<div class="condition-row"><textarea class="condition-text" placeholder="Enter Condition/Warrantee/Exclusion">${esc(x)}</textarea><button type="button" class="remove-condition-btn" title="Remove">−</button></div>`));
  }
  async function loadDistricts(stateId, selected) {
    const $d = $id("locDistrict");
    $d.empty().append(new Option("Select district", ""));
    if (stateId) {
      try {
        rows(await request(`${API}/districts?stateId=${encodeURIComponent(stateId)}`)).forEach(r => $d.append(new Option(r.Text, r.Value)));
      } catch (e) { notice(`Unable to load districts: ${e.message}`, "error"); }
    }
    if (selected) ensureOption("locDistrict", selected, String(selected));
    $d.trigger("change.select2");
    if (stateId && selected) await loadIarLocationRates();
  }
  async function loadLocation(index) {
    const x = locations[index]; if (!x) return;
    editIndex = index;
    $id("locNo").val(String(index + 1));
    ensureOption("locCompany", x.InsuredName, x.InsuredName);
    ensureOption("locCategory", x.FireProductId, x.CategoryName || categoryName(x.FireProductId));
    toggleStorageField();
    if (isStorageCategory()) { setVal("locStorageType", x.StorageType || ""); $id("locStorageType").trigger("change.select2"); }
    await loadOccupancies(n(x.FireProductId), x.OccupancyId, x.Occupancy);
    categoryRate = null;
    ensureOption("locState", x.StateId, x.StateName);
    await loadDistricts(x.StateId, x.DistrictId);
    setVal("locZone", x.Zone);
    setVal("locBuildingDescription", x.BuildingDescription || MATERIAL_DEFAULTS.locBuildingDescription); setVal("locBuildingAmount", x.BuildingAmount);
    setVal("locPlantDescription", x.PlantAndMachineryDescription || MATERIAL_DEFAULTS.locPlantDescription); setVal("locPlantAmount", x.PlantAndMachineryAmount);
    setVal("locStockDescription", x.StockAndProcessDescription || MATERIAL_DEFAULTS.locStockDescription); setVal("locStockAmount", x.StockAndProcessAmount);
    setVal("locFurnitureDescription", x.FurnitureDescription || MATERIAL_DEFAULTS.locFurnitureDescription); setVal("locFurnitureAmount", x.FurnitureAmount);
    setVal("locOtherDescription", x.OtherContentsDescription || MATERIAL_DEFAULTS.locOtherDescription); setVal("locOtherAmount", x.OtherContentsAmount);
    $("#locBuildingChk").prop("checked", x.BuildingSelected !== false); $("#locPlantChk").prop("checked", x.PlantAndMachinerySelected !== false);
    $("#locStockChk").prop("checked", x.StockAndProcessSelected !== false); $("#locFurnitureChk").prop("checked", x.FurnitureSelected !== false); $("#locOtherChk").prop("checked", x.OtherContentsSelected !== false);
    syncMaterialControls();
    renderOtherContents(x.OtherContents || []); renderConditions(x.Conditions || []); setVal("locExcessDeductible", x.ExcessDeductible || "");
    setVal("locDiscount", x.Discount); setBaseRate("locRiskRate", "locDiscount", x.RiskRate);
    $id("locEqChk").prop("checked", !!x.Earthquake); setVal("locEqDisc", x.EarthquakeDiscount); setBaseRate("locEqRate", "locEqDisc", x.EarthquakeRate);
    $id("locStChk").prop("checked", !!x.Stfi); setVal("locStDisc", x.StfiDiscount); setBaseRate("locStRate", "locStDisc", x.StfiRate);
    $id("locFlopChk").prop("checked", !!x.Flop); setVal("locAgp", x.Agp); setVal("locFlopRate", x.FlopRate);
    setVal("locProcess", x.Process || "0"); setVal("locPeriod", x.Period || 0);
    $id("locMessage").text("");
    updateLocationCount(); recalcLocationForm(); openPanel("location");
  }
  function saveLocation() {
    const $m = $id("locMessage");
    const l = readLocationForm();
    if (!val("InsuredName")) return $m.text("Select an Entity and Company code first (Insured Name is mandatory).");
    if (!l.InsuredName) return $m.text("Please select Company Name.");
    if (isStorageCategory() && !l.StorageType) return $m.text("Please select Materials Stored In (Storage Type).");
    if (!l.OccupancyId) return $m.text("Please select Occupancy.");
    if (!l.StateId) return $m.text("Please select State.");
    if (!l.DistrictId) return $m.text("Please select District.");
    if (!l.Zone) return $m.text("Please select EQ Zone.");
    if (l.TotalSumInsured <= 0) return $m.text("Enter a Sum Insured for at least one material-damage category.");
    if (l.Flop && l.Process === "0") return $m.text("Select the FLOP process.");
    if (editIndex < 0 && locations.length >= MAX_LOCATIONS) return $m.text(`Maximum ${MAX_LOCATIONS} locations can be added.`);
    $m.text("");
    const saved = calcLoc(l, ctx());
    if (editIndex >= 0) { saved.LocationId = locations[editIndex].LocationId || 0; locations[editIndex] = saved; }
    else locations.push(saved);
    locations.forEach((x, i) => x.LocationNo = i + 1);
    recalcHeader();
    notice(`Location ${editIndex >= 0 ? editIndex + 1 : locations.length} saved.`, "success");
    clearLocationForm();
  }
  function renderLocations() {
    const $b = $id("locationRows").empty();
    locations.forEach((x, i) => {
      $b.append(`<tr>
        <td>${i + 1}</td><td>${esc(x.InsuredName)}</td><td>${esc(x.CategoryName || categoryName(x.FireProductId))}</td><td>${esc(x.Occupancy)}</td>
        <td>${esc(x.StateName || x.StateId)}</td><td>${esc(x.DistrictName || x.DistrictId)}</td><td>${esc(x.Zone)}</td>
        <td class="num">${indian(x.BuildingAmount)}</td><td class="num">${indian(x.OtherContentsAmount)}</td>
        <td class="num">${indian(x.TotalSumInsured)}</td><td class="num">${indian(x.NetPremium)}</td><td class="num">${indian(x.PayablePremium)}</td>
        <td><button type="button" class="grid-action edit" data-edit-loc="${i}">Edit</button>
            <button type="button" class="grid-action delete" data-del-loc="${i}">Delete</button></td></tr>`);
    });
    $(document).on("change", ".material-check", function () { syncMaterialControl(this.id); recalcLocationForm(); });
    if (!locations.length) $b.append('<tr class="grid-empty-row"><td colspan="13">No locations added yet. Use the + button to add one.</td></tr>');
    updateLocationCount();
  }
  async function enrichLocationNames() {
    const stateMap = {};
    $("#locState option").each(function () { if (this.value) stateMap[this.value] = this.text; });
    const ids = [...new Set(locations.map(x => String(x.StateId || "")).filter(Boolean))];
    const distMap = {};
    await Promise.all(ids.map(async sid => {
      try { rows(await request(`${API}/districts?stateId=${encodeURIComponent(sid)}`)).forEach(r => distMap[`${sid}|${r.Value}`] = r.Text); } catch (_) { }
    }));
    locations.forEach(x => {
      x.StateName = stateMap[String(x.StateId)] || x.StateName || String(x.StateId || "");
      x.DistrictName = distMap[`${x.StateId}|${x.DistrictId}`] || x.DistrictName || String(x.DistrictId || "");
    });
    renderLocations();
  }

  /* ------------------------------------------------------------------ claims */
  function claimRowHtml(year, c) {
    c = c || {};
    return `<tr data-year="${esc(year)}"><td>${esc(year)}</td>
      <td><input class="cl-prem" inputmode="decimal" value="${n(c.PremiumBeforeGst)}"></td>
      <td><input class="cl-paid" inputmode="decimal" value="${n(c.ClaimPaid)}"></td>
      <td><input class="cl-out" inputmode="decimal" value="${n(c.ClaimOutstanding)}"></td>
      <td><input class="cl-inc" value="${r2(n(c.ClaimPaid) + n(c.ClaimOutstanding))}" readonly></td>
      <td><input class="cl-rem" value="${esc(c.Remarks || "")}"></td></tr>`;
  }
  function buildClaimRows(company, lob) {
    const $b = $id("claimYearRows").empty();
    claimYears.forEach(y => $b.append(claimRowHtml(y, claims.find(c => c.CompanyName === company && (c.LineOfBusiness || "") === (lob || "") && c.Year === y))));
  }
  function openClaimForm(company, lob) {
    $id("claimMessage").text("");
    ensureOption("claimCompany", company || "", company || "");
    setVal("claimLob", lob || "");
    buildClaimRows(company || "", lob || "");
    openPanel("claim");
  }
  function saveClaim() {
    const company = val("claimCompany"), lob = String(val("claimLob") || "").trim(), $m = $id("claimMessage");
    if (!company) return $m.text("Please select Company Name.");
    if (!lob) return $m.text("Please enter Line of Business.");
    const fresh = [];
    $("#claimYearRows tr").each(function () {
      const $r = $(this), prem = n($r.find(".cl-prem").val()), paid = n($r.find(".cl-paid").val()), out = n($r.find(".cl-out").val());
      const rem = String($r.find(".cl-rem").val() || "").trim();
      if (!prem && !paid && !out && !rem) return;
      const inc = r2(paid + out);
      fresh.push({ ClaimId: 0, CompanyName: company, Year: String($r.data("year")), LineOfBusiness: lob, PremiumBeforeGst: prem, ClaimPaid: paid,
        ClaimOutstanding: out, IncurredClaims: inc, ClaimsRatio: prem > 0 ? Math.round(inc / prem * 10000) / 100 : 0, Remarks: rem });
    });
    if (!fresh.length) return $m.text("Enter at least one year of claim data.");
    claims = claims.filter(c => !(c.CompanyName === company && (c.LineOfBusiness || "") === lob)).concat(fresh);
    renderClaims(); closePanel("claim");
    notice("Claim details saved.", "success");
  }
  function renderClaims() {
    const $b = $id("claimRows").empty();
    claims.forEach((c, i) => $b.append(`<tr>
      <td>${esc(c.CompanyName)}</td><td>${esc(c.Year)}</td><td>${esc(c.LineOfBusiness)}</td>
      <td class="num">${indian(c.PremiumBeforeGst)}</td><td class="num">${indian(c.ClaimPaid)}</td><td class="num">${indian(c.ClaimOutstanding)}</td>
      <td class="num">${indian(c.IncurredClaims)}</td><td class="num">${n(c.ClaimsRatio).toFixed(2)}</td><td>${esc(c.Remarks)}</td>
      <td><button type="button" class="grid-action edit" data-edit-claim="${i}">Edit</button>
          <button type="button" class="grid-action delete" data-del-claim="${i}">Delete</button></td></tr>`));
    if (!claims.length) $b.append('<tr class="grid-empty-row"><td colspan="10">No claims added yet. Use the + button to add one.</td></tr>');
    txt("claimCount", plural(claims.length, "Claim"));
  }

  /* ------------------------------------------------------------------ side panel (location / claim) */
  function openPanel(which) {
    $id("locationCard").toggle(which === "location");
    $id("claimDetailsCard").toggle(which === "claim");
    $id("iarLayout").addClass("side-open");
  }
  function closePanel() {
    $id("locationCard").hide(); $id("claimDetailsCard").hide();
    // grids stay visible below the form (sideLists is never hidden)
  }
  function gotoLocation(delta) {
    const base = editIndex >= 0 ? editIndex : locations.length;
    const target = base + delta;
    if (target < 0) return;
    if (target < locations.length) loadLocation(target);
    else if (target === locations.length && locations.length < MAX_LOCATIONS) { clearLocationForm(); openPanel("location"); }
  }

  /* ------------------------------------------------------------------ coverages / clauses */
  // STANDARD COVERAGES (sp_getAll_BSUS_Addon_Master, bsus_IsOptional = 0): always applied, ticked and locked - same as the legacy page.
  function renderStandardCoverages() {
    const list = smeLookups.StandardCoverages || [];
    $id("standardCoverageOptions").html(list.map(x => `<div class="coverage-option"><label class="clause-option"><input type="checkbox" class="addon-check" data-addon-id="${esc(x.Value)}" data-addon-type="${esc(x.AddonType)}" checked disabled> <span>${esc(x.Text)}</span></label></div>`).join("")
      || '<p class="empty-lookup">No standard coverage was returned by the API.</p>');
  }
  // ADDITIONAL COVERAGES (bsus_IsOptional = 1): tick + free-text value (legacy lblAddOnValue). selected: Map(addonId -> value)
  function renderAdditionalCoverages(selected) {
    const list = smeLookups.AdditionalCoverages || [];
    $id("additionalCoverageOptions").html(list.map(x => `<div class="coverage-option"><label class="clause-option"><input type="checkbox" class="addon-check" data-addon-id="${esc(x.Value)}" data-addon-type="${esc(x.AddonType)}" ${selected.has(String(x.Value)) ? "checked" : ""}> <span>${esc(x.Text)}</span></label>`
      + `<input class="coverage-amount addon-value" type="text" maxlength="200" data-addon-value="${esc(x.Value)}" value="${esc(selected.get(String(x.Value)) || "")}" aria-label="Value for ${esc(x.Text)}"></div>`).join("")
      || '<p class="empty-lookup">No additional coverage was returned by the API.</p>');
  }
  // CLAUSES (sp_getAll_fire_Clauses_master): standard clauses (fire_AddonId = 0) are ticked by the user ...
  function renderClauses(csv) {
    const sel = new Set(String(csv || "").split(",").map(x => x.trim()).filter(Boolean));
    $id("clauseOptions").html((smeLookups.StandardClauses || []).map(x => `<label class="clause-option"><input type="checkbox" class="clause-check" value="${esc(x.Value)}" ${sel.has(String(x.Value)) ? "checked" : ""}> <span>${esc(x.Text)}</span></label>`).join("")
      || '<p class="empty-lookup">No clauses were returned by the API.</p>');
  }
  // ... and the clauses that belong to a ticked coverage (plus the EQ / STFI / FLOP / Floter lines) are attached automatically (legacy GridAddClause).
  function refreshAutoClauses() {
    const items = [];
    if (locations.some(l => l.Earthquake)) items.push({ Text: "Earthquake Clauses" });
    if (locations.some(l => l.Stfi)) items.push({ Text: "Storm Tempest Flood and Inundation (STFI)" });
    if (locations.some(l => l.Flop)) items.push({ Text: "Fire Loss Of Profit clause" });
    if (isChecked("IsFloterPremium")) items.push({ Text: "Floter Clause" });
    const ticked = new Set($(".addon-check:checked").map(function () { return String($(this).data("addonId")); }).get());
    (smeLookups.AddonClauses || []).forEach(c => { if (ticked.has(String(c.AddonId))) items.push({ Value: c.Value, Text: c.Text }); });
    $id("autoClauseOptions").html(items.map(x => `<label class="clause-option"><input type="checkbox" ${x.Value ? `class="auto-clause-check" value="${esc(x.Value)}"` : ""} checked disabled> <span>${esc(x.Text)}</span></label>`).join("")
      || '<p class="empty-lookup">No clause is attached yet.</p>');
  }

  /* ------------------------------------------------------------------ category -> occupancy -> rate (legacy ddlFireProduct / FillOccupancy / getBasicRate) */
  function toggleStorageField() {
    const show = isStorageCategory();
    $id("locStorageTypeField").toggle(show);
    if (!show) $id("locStorageType").val("").trigger("change.select2");
  }
  async function loadOccupancies(categoryId, selectedId, selectedText) {
    let list = defaultOccupancies;
    if (categoryId) {
      try { list = rows(await request(`${API}/sme/occupancies?categoryId=${encodeURIComponent(categoryId)}`)); }
      catch (e) { notice(`Unable to load occupancies for this category: ${e.message}`, "error"); list = []; }
    }
    fillSelect("locOccupancy", list, "Select occupancy");
    if (selectedId) ensureOption("locOccupancy", selectedId, selectedText);
  }
  async function applyCategoryRate() {
    categoryRate = null;
    const cat = n(val("locCategory")), occ = n(val("locOccupancy"));
    if (!cat || !occ) return;
    const storage = isStorageCategory() ? (val("locStorageType") || "") : "";
    if (isStorageCategory() && !storage) return;              // legacy: rate waits for "Materials Stored In"
    const r = normalizeKeys(await request(`${API}/sme/rate?${new URLSearchParams({ categoryId: cat, occupancyId: occ, storageType: storage })}`));
    if (!r.Found) { notice("No rate was found for the selected category and occupancy.", "error"); return; }
    categoryRate = r;
    setBaseRate("locRiskRate", "locDiscount", r.Rate);
    if (r.StfiRate !== null && r.StfiRate !== undefined) setBaseRate("locStRate", "locStDisc", r.StfiRate);
    syncFlopRate(); recalcLocationForm();
  }

  /* ------------------------------------------------------------------ load / collect / save */
  async function load() {
    try {
      const requestedProductId = urlProductId || productId || 65;
      const requestedPolicyType = requestedProductId === 64 ? "BLUS" : "BSUS";
      model = normalizeKeys(await request(`${API}/premium-calc?${new URLSearchParams({ quotationId, quoteId, productId: requestedProductId, policyType: requestedPolicyType })}`));
      quotationId = Number(model.QuotationId || quotationId);
      quoteId = Number(model.QuoteId || quoteId);
      productId = Number(model.ProductId || requestedProductId);
    } catch (e) {
      notice(`Unable to load BLUS / BSUS data: ${e.message}. Please sign in again if your session has expired.`, "error");
      return;
    }
    try {
      smeLookups = Object.assign(smeLookups, normalizeKeys(await request(`${API}/sme/lookups`)));
    } catch (e) {
      notice(`Category, coverage and clause lists could not be loaded: ${e.message}`, "error");
    }
    ["QuotationId", "QuoteId", "ProductId", "InsuredAddress", "Mobile", "Email", "PreviousPolicyNumber", "PreviousPolicyExpiryDate", "SubjectMatterInsured",
      "CoverageDetails", "ServiceTaxRate", "FloterRate", "KcLoadRate", "SumInsuredSlab", "Notes"].forEach(k => setVal(k, model[k]));
    const loadedProductId = urlProductId || Number(model.ProductId) || 65;
    const loadedPolicyType = loadedProductId === 64 ? "BLUS" : "BSUS";
    if (document.getElementById("PolicyType")) document.getElementById("PolicyType").value = loadedPolicyType;
    if (document.getElementById("policyTypeDisplay")) document.getElementById("policyTypeDisplay").value = loadedPolicyType;
    if (document.getElementById("PolicyProductId")) document.getElementById("PolicyProductId").value = String(loadedProductId);
    if (document.getElementById("ProductId")) document.getElementById("ProductId").value = String(loadedProductId);
    if (document.getElementById("policyTitle")) document.getElementById("policyTitle").textContent = loadedPolicyType === "BLUS"
      ? "BHARAT LAGHU UDYAM SURAKSHA POLICY (BLUS)"
      : "BHARAT SOOKSHMA UDYAM SURAKSHA POLICY (BSUS)";
    if (!val("CoverageDetails")) setVal("CoverageDetails", model.Coverage);
    setVal("InsuredName", model.InsuredName); setVal("InceptionDate", model.InceptionDate); setVal("ExpiryDate", model.ExpiryDate);
    setVal("PrevInceptionDate", model.PreviousPolicyDate); setVal("PrevExpiryDate", model.PreviousPolicyExpiryDate || (model.PreviousPolicyDate ? addDays(model.PreviousPolicyDate, 364) : ""));
    if (model.QuotationId) {
      if (!model.IsFloterPremium && n(model.FloterPremium) > 0) model.IsFloterPremium = true;
      if (n(model.FloterPremium) > 0 && n(model.TotalSumInsured) > 0) setVal("FloterRate", r2(n(model.FloterPremium) / n(model.TotalSumInsured) * 100));
      if (n(model.KcLoadPremium) > 0 && n(model.NetPremium) > 0) setVal("KcLoadRate", r2(n(model.KcLoadPremium) / n(model.NetPremium) * 100));
    }
    $id("IsFloterPremium").prop("checked", !!model.IsFloterPremium);
    String(model.SumInsuredSlab || "").split(",").map(s => s.trim()).filter(Boolean).forEach(l => $(`.slab-check[data-label="${l}"]`).prop("checked", true));

    fillSelect("InsuranceCompanyId", model.InsuranceCompanies, "Select company", model.InsuranceCompanyId);
    defaultOccupancies = rows(model.Occupancies);
    fillSelect("locCategory", smeLookups.Categories, "Select category");
    fillSelect("locOccupancy", defaultOccupancies, "Select occupancy");
    fillSelect("locState", model.States, "Select state");
    $id("locZone").empty().append(new Option("Select zone", "")).append(EQ_ZONES.map(z => new Option(z, z)));

    extraDescriptions = [];   // "Extra description" UI removed from Add-on Covers
    addons = [];
    claims = model.Claims || [];
    claimYears = (model.ClaimYears && model.ClaimYears.length) ? model.ClaimYears : (() => { const y = new Date().getFullYear(); return Array.from({ length: 5 }, (_, i) => `${y - 5 + i}-${y - 4 + i}`); })();
    // category is stored per location (fk_FireProductId); older rows fall back to the quotation-level category
    locations = (model.Locations || []).map((x, i) => {
      const cat = x.FireProductId ?? model.FireProductId ?? null;
      return { ...x, LocationNo: i + 1, FireProductId: cat, StorageType: x.StorageType || model.StorageType || "", CategoryName: categoryName(cat) };
    });
    savedEntityName = model.EntityName || "";
    savedCompanyCodes = String(model.SelectedCompanyCodes || "").split(",").map(s => s.trim()).filter(Boolean);

    $id("quoteBadge").text(model.QuotationId ? "Existing quotation" : "New quotation");
    $id("quoteNumber").text(model.UniqueNumber ? `Unique Number: ${model.UniqueNumber}` : (model.QuoteId ? `Quote ID: ${model.QuoteId}` : ""));
    $id("saveBtn").prop("hidden", !!model.QuotationId); $id("updateBtn").prop("hidden", !model.QuotationId);
    $id("welcomeUser").text(`Welcome ${sessionStorage.getItem("userName") || sessionStorage.getItem("UserName") || ""}`.trim());

    const selectedAddons = new Map((model.Addons || []).map(a => [String(a.AddonId), a.Value || ""]));
    renderStandardCoverages(); renderAdditionalCoverages(selectedAddons);
    renderClauses(model.ClausesCsv); renderClaims();
    recalcHeader(); clearLocationForm();
    syncCompanyDropdowns(String(model.InsuredName || "").split(",").map(s => s.trim()).filter(Boolean));

    try { await loadEntities(); }
    catch (e) { notice(`Entity list could not be loaded: ${e.message}`, "error"); }
    // the saved names may be nicer than the stripped option text; keep saved Insured Name when editing
    if (model.QuotationId && model.InsuredName) {
      if (document.getElementById("PolicyType")) document.getElementById("PolicyType").value = loadedPolicyType;
      if (document.getElementById("policyTitle")) document.getElementById("policyTitle").textContent = loadedPolicyType === "BLUS"
        ? "BHARAT LAGHU UDYAM SURAKSHA POLICY (BLUS)"
        : "BHARAT SOOKSHMA UDYAM SURAKSHA POLICY (BSUS)";
    }
    setVal("InsuredName", model.InsuredName);
    await enrichLocationNames();
    closePanel();
    if (params.get("success") === "1") notice(`Quotation saved successfully.${model.UniqueNumber ? " Unique Number: " + model.UniqueNumber : ""}`, "success");
  }
  function collectModel() {
    recalcHeader();
    const m = {};
    m.PolicyType = document.getElementById("PolicyType")?.value || "BSUS";
    m.ProductId = m.PolicyType === "BLUS" ? 64 : 65;
    ["InsuredName", "InsuredAddress", "Mobile", "Email", "EntityName", "EntityId", "SelectedCompanyCodes", "PreviousPolicyNumber", "InceptionDate",
      "ExpiryDate", "SubjectMatterInsured", "CoverageDetails", "Notes"].forEach(k => m[k] = val(k) || "");
    m.Coverage = m.CoverageDetails;
    m.PreviousPolicyDate = val("PrevInceptionDate") || "";
    ["QuotationId", "QuoteId", "ProductId", "InsuranceCompanyId", "TotalSumInsured", "BuildingRate", "OdDiscount", "DiscountAmount",
      "RateAfterDiscount", "TotalFirePremium", "EarthquakeAmount", "EarthquakeRate", "EarthquakeDiscount", "EarthquakePremium",
      "StfiAmount", "StfiRate", "StfiDiscount", "StfiPremium", "Agp", "FlopRate", "FlopPremium", "NetPremium", "FloterRate", "FloterPremium",
      "KcLoadRate", "KcLoadPremium", "GrossNetPremium", "ServiceTaxRate", "ServiceTax", "PremiumPayable"].forEach(k => m[k] = n(val(k)));
    m.IsFloterPremium = isChecked("IsFloterPremium");
    m.SumInsuredSlab = $(".slab-check:checked").map(function () { return $(this).data("label"); }).get().join(", ");
    $id("SumInsuredSlab").val(m.SumInsuredSlab);
    // standard clauses ticked by the user + clauses attached through the ticked coverages
    const stdClauses = $(".clause-check:checked").map(function () { return this.value; }).get();
    const autoClauses = $(".auto-clause-check").map(function () { return this.value; }).get();
    m.ClausesCsv = [...new Set([...stdClauses, ...autoClauses])].join(",");
    m.QuoteStatus = "Draft";
    m.UniqueNumber = model.UniqueNumber || "";
    m.PreviousPolicyDate = val("PrevInceptionDate");
    m.PreviousPolicyExpiryDate = val("PrevExpiryDate");
    m.ProposalPolicyInceptionDate = val("InceptionDate");
    m.ProposalPolicyExpiryDate = val("ExpiryDate");
    // Standard coverages are always ticked; additional coverages only when ticked (legacy: if chk.Checked -> sp_insert_Fire_BSUS_Quotation_Addon_master)
    m.Addons = $(".addon-check:checked").map(function () {
      const id = String($(this).data("addonId"));
      return { AddonId: Number(id), AddonType: Number($(this).data("addonType")) || 0, Selected: true, Value: String($(`[data-addon-value="${id}"]`).val() || "").trim() };
    }).get();
    m.ExtraDescriptions = []; m.Claims = claims;
    // page-level values that are only persisted on the location rows must travel with every location so they can be bound back
    m.Locations = locations.map((x, i) => ({
      ...x, LocationNo: i + 1,
      ListedEntity: m.EntityName, CompanyCode: m.SelectedCompanyCodes, Address: m.InsuredAddress, Mobile: m.Mobile, Email: m.Email,
      PreviousPolicyNumber: m.PreviousPolicyNumber, PreviousPolicyDate: m.PreviousPolicyDate, InceptionDate: m.InceptionDate, ExpiryDate: m.ExpiryDate,
      InsuranceCompanyId: m.InsuranceCompanyId, ClausesCsv: m.ClausesCsv
    }));
    return m;
  }
  async function save(isUpdate) {
    if (!val("ddlListedEntityMaster")) return notice("Please select an Entity.", "error");
    if (!($id("ddlListedCompanyCode").val() || []).length) return notice("Please select at least one Company code.", "error");
    if (!String(val("InsuredName") || "").trim()) return notice("Insured Name is required.", "error");
    if (!validateContact(true)) return;
    if (!val("InsuranceCompanyId")) return notice("Please select an Insurance Company.", "error");
    if (!val("InceptionDate") || !val("ExpiryDate")) return notice("Proposal Inception Date and Expiry Date are required.", "error");
    if (val("ExpiryDate") < val("InceptionDate")) return notice("Expiry Date must be on or after Inception Date.", "error");
    if (!String(val("SubjectMatterInsured") || "").trim()) return notice("Subject Matter Insured is required.", "error");
    if (!String(val("CoverageDetails") || "").trim()) return notice("Coverage is required.", "error");
    if (!locations.length) return notice("Add at least one location using INSURED DETAILS & SUM INSURED (+).", "error");
    const $btn = $id(isUpdate ? "updateBtn" : "saveBtn");
    $btn.prop("disabled", true).text(isUpdate ? "Updating..." : "Saving...");
    try {
      const result = await request(`${API}/${isUpdate ? "update" : "save"}`, { method: "POST", body: JSON.stringify(collectModel()) });
      // Stay on the page and re-bind the saved data (a redirect reloaded the page and left it blank)
      if (!Number(result?.quotationId || quotationId)) throw new Error("Saved, but the server did not return a QuotationId.");
      quotationId = Number(result?.quotationId || quotationId);
      quoteId = Number(result?.quoteId || quoteId);
      productId = Number(result?.productId || val("ProductId") || productId);
      history.replaceState(null, "", `${location.pathname}?quotationId=${quotationId}&quoteId=${quoteId}&productId=${productId}`);
      const savedUnique = result?.uniqueNumber || "";
      if (savedUnique) model.UniqueNumber = savedUnique;
      await load();
      const unique = model.UniqueNumber || savedUnique;
      const savedProductId = Number(val("ProductId") || result?.productId || productId || model.ProductId);
      const productName = savedProductId === 64 ? "BLUS" : "BSUS";
      notice(`${productName} quotation ${isUpdate ? "updated" : "saved"} successfully.${unique ? " Unique Number: " + unique : ""}`, "success");
    } catch (e) {
      notice(e.message || "Unable to save the Fire Industrial quotation.", "error");
    } finally {
      $btn.prop("disabled", false).text(isUpdate ? "Update Quotation" : "Save Quotation");
    }
  }

  async function loadIarLocationRates() {
    const occupancyId = val("locOccupancy");
    const categoryId = n(val("locCategory"));
    const stateId = val("locState");
    const districtId = val("locDistrict");
    if (!occupancyId || !stateId || !districtId) return;
    const params = new URLSearchParams({
      occupancyId: String(occupancyId),
      inceptionDate: val("InceptionDate") || new Date().toISOString().slice(0, 10),
      countryId: String(n(val("CountryId")) || 1),
      stateId: String(stateId),
      districtId: String(districtId)
    });
    try {
      // Use the same IAR endpoint/rating rules so the two products remain consistent.
      const r = await request(`/api/iar/location-rates?${params}`);
      if (r.zone) {
        ensureOption("locZone", r.zone, r.zone);
        setVal("Zone", r.zone);
      }
      // the IAR occupancy ids only belong to the default list: for a chosen category the fire rate (and its own STFI rate) comes from /sme/rate
      const ownStfi = categoryRate && categoryRate.StfiRate !== null && categoryRate.StfiRate !== undefined;
      if (!categoryId && r.fireRate !== undefined && (editIndex < 0 || baseOf("locRiskRate") === 0)) setBaseRate("locRiskRate", "locDiscount", r.fireRate);
      if (r.eqRate !== undefined) setBaseRate("locEqRate", "locEqDisc", r.eqRate);
      if (r.stfiRate !== undefined && !ownStfi) setBaseRate("locStRate", "locStDisc", r.stfiRate);
      if (categoryId) syncFlopRate();
      else {
        const flopRate = n(r.fireRate ?? baseOf("locRiskRate")) + n(r.eqRate ?? baseOf("locEqRate")) + n(r.stfiRate ?? baseOf("locStRate"));
        setVal("locFlopRate", flopRate.toFixed(3));
      }
      recalcLocationForm();
    } catch (e) {
      console.warn("IAR reference rates could not be loaded", e);
      notice(`Unable to load IAR location rates: ${e.message}`, "error");
    }
  }

  /* ------------------------------------------------------------------ events */
  function bind() {
    // Select2 raises jQuery events, so every dropdown handler must use .on() from jQuery.
    $id("ddlListedEntityMaster").on("change", async function () {
      try { await loadCompanyCodes($(this).val(), []); }
      catch (e) { notice(`Unable to load company codes: ${e.message}`, "error"); }
    });
    $id("ddlListedCompanyCode").on("change", onCompanyCodesChanged);

    $id("locState").on("change", function () { loadDistricts($(this).val()); });
    $id("locDistrict").on("change", loadIarLocationRates);
    $id("InceptionDate").on("change", loadIarLocationRates);
    // Category (legacy ddlFireProduct): clears the occupancy + fire/STFI rate, shows Storage Type for storage risks, reloads the occupancy list
    $id("locCategory").on("change", async function () {
      categoryRate = null;
      toggleStorageField();
      setBaseRate("locRiskRate", "locDiscount", 0); setBaseRate("locStRate", "locStDisc", 0);
      syncFlopRate(); recalcLocationForm();
      await loadOccupancies(n($(this).val()), "", "");
    });
    $id("locStorageType").on("change", async function () {
      try { await applyCategoryRate(); } catch (e) { notice(e.message, "error"); }
    });
    $id("locOccupancy").on("change", async function () {
      const id = n($(this).val());
      if (!id) return;
      try {
        await loadIarLocationRates();
        if (n(val("locCategory")) > 0) { await applyCategoryRate(); return; }
        const res = await request(`${API}/building-rate?buildingTypeId=${id}`);
        const rate = res ? (res.rate ?? res.Rate ?? null) : null;
        if (rate !== null && (editIndex < 0 || baseOf("locRiskRate") === 0)) { setBaseRate("locRiskRate", "locDiscount", rate); syncFlopRate(); }
        recalcLocationForm();
      } catch (e) { notice(`Unable to load risk rate: ${e.message}`, "error"); }
    });
    $(document).on("change", ".addon-check", refreshAutoClauses);
    $id("locNo").on("change", function () {
      const idx = n($(this).val()) - 1;
      if (idx < locations.length) loadLocation(idx);
      else { $(this).val(String(Math.min(locations.length + 1, MAX_LOCATIONS))); if (idx > locations.length) notice("Locations must be added in sequence.", "info"); }
    });
    $("#locationCard").on("input change", "input,select", function () {
      const rateOf = { locDiscount: "locRiskRate", locEqDisc: "locEqRate", locStDisc: "locStRate" };
      const discOf = { locRiskRate: "locDiscount", locEqRate: "locEqDisc", locStRate: "locStDisc" };
      if (rateOf[this.id]) {            // discount typed -> the Rate (%) field follows automatically
        const d = Math.min(100, Math.max(0, n(this.value)));
        if (n(this.value) !== d) this.value = d;
        $id(rateOf[this.id]).val(netRate(baseOf(rateOf[this.id]), d).toFixed(3));
        syncFlopRate();
      } else if (discOf[this.id]) {     // rate typed -> remember it as the new base for the current discount
        const d = Math.min(100, Math.max(0, n(val(discOf[this.id]))));
        $(this).data("base", d < 100 ? n(this.value) / (1 - d / 100) : n(this.value));
        syncFlopRate();
      }
      recalcLocationForm();
    });

    const HDR_DISC = { OdDiscount: "Discount", EarthquakeDiscount: "EarthquakeDiscount", StfiDiscount: "StfiDiscount" };
    $("#OdDiscount,#EarthquakeDiscount,#StfiDiscount").on("input change", function (e) {
      if (!locations.length) { if (e.type === "change") { this.value = "0.000"; notice("Add a location first; these discounts are applied to the saved locations.", "info"); } return; }
      const pct = Math.min(100, Math.max(0, n(this.value)));
      locations.forEach(l => { l[HDR_DISC[this.id]] = pct; });
      recalcHeader(e.type === "change" ? "" : this.id);
      if (editIndex >= 0 && locations[editIndex]) {   // keep an open location form in step
        const x = locations[editIndex];
        setVal("locDiscount", x.Discount); setVal("locEqDisc", x.EarthquakeDiscount); setVal("locStDisc", x.StfiDiscount);
        recalcLocationForm();
      }
    });
    $("#ServiceTaxRate,#FloterRate,#KcLoadRate,#IsFloterPremium").on("input change", () => { recalcHeader(); recalcLocationForm(); });
    $(document).on("input change", "[data-addon-sel],[data-addon-amt],[data-addon-rate]", function () {
      const t = $(this), d = t.data();
      if (d.addonSel !== undefined) addons[d.addonSel].Selected = this.checked;
      if (d.addonAmt !== undefined) { const s = String(t.val() || "").trim(); addons[d.addonAmt].Value = s; addons[d.addonAmt].Amount = /^[\d,]*\.?\d+$/.test(s) ? n(s) : 0; }
      if (d.addonRate !== undefined) addons[d.addonRate].Rate = n(t.val());
      recalcHeader();
    });
    // location / claim panels
    $id("openLocationBtn").on("click", () => { clearLocationForm(); openPanel("location"); });
    $id("openClaimBtn").on("click", () => openClaimForm("", ""));
    $("#closeLocationBtn,#closeClaimBtn,#cancelClaimBtn").on("click", closePanel);
    $id("clearLocationBtn").on("click", clearLocationForm);
    $id("saveLocationBtn").on("click", saveLocation);
    $id("prevLocationBtn").on("click", () => gotoLocation(-1));
    $id("nextLocationBtn").on("click", () => gotoLocation(1));
    $id("saveClaimBtn").on("click", saveClaim);
    $id("addOtherContentBtn").on("click", () => { const items = readLocationForm().OtherContents || []; items.push({}); renderOtherContents(items); });
    $id("addConditionBtn").on("click", () => { const items = readLocationForm().Conditions || []; items.push(""); renderConditions(items); });
    $(document).on("click", ".remove-content-btn", function () { $(this).closest(".other-content-row").remove(); recalcLocationForm(); });
    $(document).on("click", ".remove-condition-btn", function () { const rows = $("#conditionRows .condition-row"); if (rows.length > 1) $(this).closest(".condition-row").remove(); else $(this).siblings(".condition-text").val(""); });
    $(document).on("click", "[data-edit-loc]", function () { loadLocation(Number($(this).data("editLoc"))); });
    $(document).on("click", "[data-del-loc]", function () {
      if (!confirm("Delete this location?")) return;
      locations.splice(Number($(this).data("delLoc")), 1);
      locations.forEach((x, i) => x.LocationNo = i + 1);
      recalcHeader(); clearLocationForm();
    });
    $(document).on("click", "[data-edit-claim]", function () { const c = claims[Number($(this).data("editClaim"))]; if (c) openClaimForm(c.CompanyName, c.LineOfBusiness); });
    $(document).on("click", "[data-del-claim]", function () { claims.splice(Number($(this).data("delClaim")), 1); renderClaims(); });
    $id("claimCompany").on("change", () => buildClaimRows(val("claimCompany"), String(val("claimLob") || "").trim()));
    $id("claimLob").on("change blur", () => buildClaimRows(val("claimCompany"), String(val("claimLob") || "").trim()));
    $id("claimYearRows").on("input", ".cl-paid,.cl-out", function () {
      const $r = $(this).closest("tr");
      $r.find(".cl-inc").val(r2(n($r.find(".cl-paid").val()) + n($r.find(".cl-out").val())));
    });

    // accordions
    $("[data-accordion]").on("click", function () {
      const $b = $id($(this).data("accordion")), open = !$b.is(":visible");
      $b.toggle(open); $(this).find(".accordion-toggle-icon").text(open ? "\u2212" : "+");
    });

    // dates
    $id("InceptionDate").on("change blur", () => { if (val("InceptionDate")) setVal("ExpiryDate", addDays(val("InceptionDate"), 364)); });
    $id("PrevInceptionDate").on("change blur", () => { if (val("PrevInceptionDate")) setVal("PrevExpiryDate", addDays(val("PrevInceptionDate"), 364)); });

    // toolbar
    $id("saveBtn").on("click", () => save(false));
    $id("updateBtn").on("click", () => save(true));
    $id("generateSlipBtn").off("click").on("click", e => { e.preventDefault(); openPrintPage(); });
    $id("logoutBtn").on("click", () => { sessionStorage.clear(); location.href = "/AdminLogin.html"; });
    $id("utilitiesForm").on("submit", e => e.preventDefault());
  }

  function savedQuotationIds(requireQuotationId = true) {
    const quote = Number(quoteId || val("QuoteId") || 0);
    const quotation = Number(quotationId || val("QuotationId") || 0);
    if (!quote || (requireQuotationId && !quotation)) {
      notice("Please save the quotation first.", "error");
      return null;
    }
    const product = Number(productId || val("ProductId") || val("PolicyProductId") || urlProductId || 65);
    return { quote, quotation, product };
  }

  function openPrintPage() {
    const ids = savedQuotationIds();
    if (!ids) return;
    const policyType = ids.product === 64 ? "BLUS" : "BSUS";
    const query = new URLSearchParams({
      Info: String(ids.product),
      quotationId: String(ids.quotation),
      quoteid: String(ids.quote),
      quoteId: String(ids.quote),
      productId: String(ids.product),
      policyType
    });
    location.assign(`${PRINT_PAGE}?${query}`);
  }

  function openComparePage() {
    const ids = savedQuotationIds(false);
    if (!ids) return;
    const policyType = ids.product === 64 ? "BLUS" : "BSUS";
    location.assign(`/BSUS_BLUS/Compare.html?Info=${encodeURIComponent(ids.product)}&quoteId=${encodeURIComponent(ids.quote)}&policyType=${policyType}`);
  }

  $(function () {
    initSelect2();
    ensureLocationNumbers();
    bindContactValidation();
    bind();
    load();
  });
})(jQuery);
