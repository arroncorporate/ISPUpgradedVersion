/* Storage Fire Premium Calculator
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
  const API = "/api/storage-fire";

  let model = {};
  let locations = [];
  let claims = [];
  let extraDescriptions = [];
  let addons = [];
  let claimYears = [];
  let editIndex = -1;
  let savedEntityName = "";
  let savedCompanyCodes = [];

  const params = new URLSearchParams(location.search);
  const qp = (...names) => { for (const [k, v] of params) if (v && names.some(x => x.toLowerCase() === k.toLowerCase())) return v; return ""; };
  let quotationId = Number(qp("quotationId") || 0);
  let quoteId = Number(qp("quoteId") || 0);
  let productId = Number(qp("productId", "Info") || 0);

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

  const DEFAULT_DEDUCTIBLES = [
    { DeductibleId: 0, Deductible: "Excess", DeductibleValue: "5% of claim amount. Subj. to a min. of 10 Lakhs, where TSI of the entity is less than 1500 Cr & 25 Lakhs where it is more than 1500Cr." },
    { DeductibleId: 0, Deductible: "MBD", DeductibleValue: "5% of claim amount. Subj. to a min. of 10 Lakhs, where TSI of the entity is less than 1500 Cr & 25 Lakhs where it is more than 1500Cr." },
    { DeductibleId: 0, Deductible: "Material Damage", DeductibleValue: "5% of claim amount. Subj. to a min. of 10 Lakhs, where TSI of the entity is less than 1500 Cr & 25 Lakhs where it is more than 1500Cr." },
    { DeductibleId: 0, Deductible: "FLOP", DeductibleValue: "7 Days of Gross profit of the affected unit/ department, where TSI of the entity is less than 1500 Cr & 14 days of Gross profit of the affected unit/ department, where it is more than 1500Cr.." },
    { DeductibleId: 0, Deductible: "MLOP", DeductibleValue: "7 Days of Gross profit of the affected unit/ department, where TSI of the entity is less than 1500 Cr & 14 days of Gross profit of the affected unit/ department, where it is more than 1500Cr.." }
  ];
  function deductibleRowHtml(d = {}) {
    return `<div class="ded-row" data-id="${Number(d.DeductibleId) || 0}">
      <div class="ded-col"><label>Deductible</label><input type="text" class="iar-input ded-name" maxlength="500" value="${esc(d.Deductible)}"></div>
      <div class="ded-col ded-col-value"><label>Deductible Value</label><textarea class="iar-textarea ded-value" rows="3">${esc(d.DeductibleValue)}</textarea></div>
      <button type="button" class="ded-remove" title="Remove" aria-label="Remove deductible">&times;</button></div>`;
  }
  function renderDeductibles(list) {
    $id("deductibleRows").html((Array.isArray(list) && list.length ? list : DEFAULT_DEDUCTIBLES).map(deductibleRowHtml).join(""));
  }
  function readDeductibles() {
    const result = [];
    $id("deductibleRows .ded-row").each(function () {
      const name = String($(this).find(".ded-name").val() || "").trim();
      const value = String($(this).find(".ded-value").val() || "").trim();
      if (name || value) result.push({ DeductibleId: Number($(this).attr("data-id")) || 0, Deductible: name, DeductibleValue: value });
    });
    return result;
  }
  function syncSumInsuredInputs() {
    $(".si-row").each(function () {
      const $row = $(this), $check = $row.find(".si-chk"), checked = $check.is(":checked");
      $row.find(".si-amt,.si-desc").prop("disabled", !checked);
    });
  }
  const firstValue = (...values) => values.find(v => v !== undefined && v !== null && String(v).trim() !== "") ?? "";
  function propertyValue(source, names) {
    if (!source || typeof source !== "object") return "";
    for (const name of names) {
      const key = Object.keys(source).find(k => k.toLowerCase() === name.toLowerCase());
      if (key) {
        const value = source[key];
        if (value !== undefined && value !== null && String(value).trim() !== "") return value;
      }
    }
    return "";
  }
  const addonId = a => propertyValue(a, ["AddonId", "AddonID", "fire_AddonId", "fire_Addon_ID", "Id"]);
  const addonName = a => firstValue(propertyValue(a, ["AddonName", "Addon_Name", "fire_AddonName", "fire_Addon_Name", "Name"]), "Add-on");
  const addonValue = a => propertyValue(a, ["Value", "AddonValue", "Addon_Value", "st_Addon_Value", "st_AddonValue", "fire_Addon_Value", "Fire_Addon_Value", "fire_AddonValue"]);
  const DEFAULT_DESC = {
    Building: "Building including Plinth & Foundation, Compound Wall, Gate, Internal Roads, Drainage System etc and such other civil work including underground tanks in the premises and all other civil structures situated under the premises etc.",
    Plant: "Plant & Machinery including Solar Panels, Electrical Installations, Pipes and cables and the Pipes/Cables outside the Premises connected to the Premises. Including P&M at underground tanks and all machinery within the premises.",
    Stock: "Stock of Every Description including Stock & Stock in Process, FG, WIP, RM, PM, Spares, Stores, Consumables, Conventional and Non-conventional Fuels etc or any type of goods/material stored/kept in the premises.",
    Furniture: "Furniture and Fixtures, Electrical/Electronic Equipments, Office Equipments including computers and all other miscellaneous contents etc.",
    Other: "Other Contents (Pipes and cables and the Pipes/Cables outside the Premises connected to the Premises etc)."
  };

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
    return {
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...(loginId ? { "X-Login-Id": loginId } : {}),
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
    $("#ddlListedEntityMaster,#InsuranceCompanyId,#locCompany,#locOccupancy,#locState,#locDistrict,#claimCompany")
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
  function extraContentsTotal(items) { return (items || []).reduce((total, item) => total + n(item.Amount), 0); }
  function calcLoc(l, c) {
    const si = n(l.BuildingAmount) + n(l.PlantAndMachineryAmount) + n(l.StockAndProcessAmount) + n(l.FurnitureAmount) + n(l.OtherContentsAmount) + extraContentsTotal(l.ExtraContents);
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
      ListedEntity: val("EntityName") || "", CompanyCode: (val("ddlListedCompanyCode") || []).join(","),
      InsuredName: val("locCompany") || "",
      OccupancyId: n(val("locOccupancy")),
      Occupancy: val("locOccupancy") ? $("#locOccupancy option:selected").text() : "",
      CountryId: 1,
      StateId: n(val("locState")), StateName: val("locState") ? stateText : "",
      DistrictId: n(val("locDistrict")), DistrictName: val("locDistrict") ? distText : "",
      Zone: val("locZone") || "",
      StorageType: val("locStorageType") || "",
      IsFloterPremium: ctx().floterOn,
      BuildingDescription: val("locBuildingDescription") || "", BuildingAmount: n(val("locBuildingAmount")),
      PlantAndMachineryDescription: val("locPlantDescription") || "", PlantAndMachineryAmount: n(val("locPlantAmount")),
      StockAndProcessDescription: val("locStockDescription") || "", StockAndProcessAmount: n(val("locStockAmount")),
      FurnitureDescription: val("locFurnitureDescription") || "", FurnitureAmount: n(val("locFurnitureAmount")),
      OtherContentsDescription: val("locOtherDescription") || "", OtherContentsAmount: n(val("locOtherAmount")),
      ExtraContents: readExtraContents(),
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
  function renderExtraContents(items) {
    const rows = (items || []).map(x => ({ Description: x.Description || "", Amount: n(x.Amount) }));
    $id("extraContentsRows").html(rows.map((x, i) => `
      <div class="si-row extra-row">
        <div class="si-label"><span>Other Content ${i + 1}</span></div>
        <textarea class="si-desc extra-desc" rows="2" data-extra-desc="${i}" maxlength="500" placeholder="Description">${esc(x.Description)}</textarea>
        <div class="si-extra-amt"><input class="si-amt extra-amount" data-extra-amount="${i}" type="number" min="0" step="0.01" value="${x.Amount}">
          <button type="button" class="extra-del-btn" data-remove-extra="${i}" title="Remove" aria-label="Remove row">&times;</button></div>
      </div>`).join(""));
  }
  function readExtraContents() {
    const out = [];
    $id("extraContentsRows").find(".extra-row").each(function () {
      const description = String($(this).find(".extra-desc").val() || "").trim();
      const amount = n($(this).find(".extra-amount").val());
      if (description || amount > 0) out.push({ Description: description, Amount: amount });
    });
    return out;
  }
  function addExtraContent() {
    const items = readExtraContents();
    items.push({ Description: "", Amount: 0 });
    renderExtraContents(items);
    $id("extraContentsRows").find(".extra-desc").last().trigger("focus");
  }
  function clearLocationForm() {
    editIndex = -1;
    $id("locNo").val(String(Math.min(locations.length + 1, MAX_LOCATIONS)));
    const cur = $id("locCompany").find("option").length === 2 ? $id("locCompany").find("option").eq(1).val() : "";
    $id("locCompany").val(cur).trigger("change.select2");
    $("#locOccupancy,#locState").val("").trigger("change.select2");
    $id("locDistrict").empty().append(new Option("Select district", "")).trigger("change.select2");
    $id("locZone").val("");
    setVal("locBuildingDescription", DEFAULT_DESC.Building);
    setVal("locPlantDescription", DEFAULT_DESC.Plant);
    setVal("locStockDescription", DEFAULT_DESC.Stock);
    setVal("locFurnitureDescription", DEFAULT_DESC.Furniture);
    setVal("locOtherDescription", DEFAULT_DESC.Other);
    renderExtraContents([]);
    setVal("locStorageType", "");
    ["locBuildingAmount", "locPlantAmount", "locStockAmount", "locFurnitureAmount", "locOtherAmount", "locRiskRate", "locDiscount", "locEqRate", "locEqDisc", "locStRate", "locStDisc", "locAgp", "locFlopRate", "locPeriod"].forEach(i => setVal(i, "0"));
    setVal("locProcess", "0");
    $("#locRiskRate,#locEqRate,#locStRate").data("base", 0);
    $("#locEqChk,#locStChk").prop("checked", true); $id("locFlopChk").prop("checked", false);
    $(".si-chk").prop("checked", false);
    syncSumInsuredInputs();
    $id("locMessage").text("");
    updateLocationCount(); recalcLocationForm();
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
    ensureOption("locOccupancy", x.OccupancyId, x.Occupancy);
    ensureOption("locState", x.StateId, x.StateName);
    await loadDistricts(x.StateId, x.DistrictId);
    setVal("locZone", x.Zone); setVal("locStorageType", x.StorageType || "");
    setVal("locBuildingDescription", firstValue(x.BuildingDescription, DEFAULT_DESC.Building)); setVal("locBuildingAmount", x.BuildingAmount);
    setVal("locPlantDescription", firstValue(x.PlantAndMachineryDescription, DEFAULT_DESC.Plant)); setVal("locPlantAmount", x.PlantAndMachineryAmount);
    setVal("locStockDescription", firstValue(x.StockAndProcessDescription, DEFAULT_DESC.Stock)); setVal("locStockAmount", x.StockAndProcessAmount);
    setVal("locFurnitureDescription", firstValue(x.FurnitureDescription, DEFAULT_DESC.Furniture)); setVal("locFurnitureAmount", x.FurnitureAmount);
    setVal("locOtherDescription", firstValue(x.OtherContentsDescription, DEFAULT_DESC.Other)); setVal("locOtherAmount", x.OtherContentsAmount);
    renderExtraContents(x.ExtraContents || []);
    $(".si-chk").each(function () { $(this).prop("checked", n($id($(this).data("siAmount")).val()) > 0); }); syncSumInsuredInputs();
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
    if (!l.OccupancyId) return $m.text("Please select Occupancy.");
    if (!l.StateId) return $m.text("Please select State.");
    if (!l.DistrictId) return $m.text("Please select District.");
    if (!l.Zone) return $m.text("Please select EQ Zone.");
    if (l.BuildingAmount + l.PlantAndMachineryAmount + l.StockAndProcessAmount + l.FurnitureAmount + l.OtherContentsAmount + extraContentsTotal(l.ExtraContents) <= 0) return $m.text("Enter at least one Sum Insured amount.");
    if (!l.StorageType) return $m.text("Please select Storage Type.");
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
      const extraContents = extraContentsTotal(x.ExtraContents);
      const otherContents = n(x.OtherContentsAmount) + extraContents;
      const si = n(x.BuildingAmount) + n(x.PlantAndMachineryAmount) + n(x.StockAndProcessAmount) + n(x.FurnitureAmount) + otherContents;
      $b.append(`<tr>
        <td>${i + 1}</td><td>${esc(x.InsuredName)}</td><td>${esc(x.Occupancy)}</td>
        <td>${esc(x.StateName || x.StateId)}</td><td>${esc(x.DistrictName || x.DistrictId)}</td><td>${esc(x.Zone)}</td>
        <td class="num">${indian(si || x.TotalSumInsured)}</td><td>${esc(x.StorageType || "")}</td>
        <td class="num">${indian(x.NetPremium)}</td><td class="num">${indian(x.PayablePremium)}</td>
        <td><button type="button" class="grid-action edit" data-edit-loc="${i}">Edit</button>
            <button type="button" class="grid-action delete" data-del-loc="${i}">Delete</button></td></tr>`);
    });
    if (!locations.length) $b.append('<tr class="grid-empty-row"><td colspan="11">No locations added yet. Use the + button to add one.</td></tr>');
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

  /* ------------------------------------------------------------------ add-ons / extras / clauses */
  function renderAddons() {
    $id("addonRows").html(addons.map((a, i) => `<div class="addon-cover-row">
      <label class="addon-cover-label"><input type="checkbox" data-addon-sel="${i}" ${a.Selected ? "checked" : ""} aria-label="Include ${esc(addonName(a))}"><span>${esc(addonName(a))}</span></label>
      <input class="addon-cover-amount" type="text" maxlength="100" data-addon-amt="${i}" value="${esc(firstValue(a.Value, addonValue(a), n(a.Amount) > 0 ? a.Amount : ""))}" aria-label="Amount for ${esc(addonName(a))}">
      <input type="hidden" data-addon-rate="${i}" value="${n(a.Rate)}">
    </div>`).join("") || '<p class="empty-lookup">No add-ons returned by the Storage add-on master.</p>');
    syncAddonSelectAll();
  }
  function syncAddonSelectAll() {
    const el = $id("addonSelectAll")[0];
    if (!el) return;
    const selected = addons.filter(a => a.Selected).length;
    el.checked = addons.length > 0 && selected === addons.length;
    el.indeterminate = selected > 0 && selected < addons.length;
    el.disabled = addons.length === 0;
  }
  function renderClauses(list, csv) {
    const sel = new Set(String(csv || "").split(",").map(x => x.trim()).filter(Boolean));
    $id("clauseOptions").html(rows(list).map(x =>
      `<label class="clause-option"><input type="checkbox" class="clause-check" value="${esc(x.Value)}" ${sel.has(x.Value) ? "checked" : ""}> <span>${esc(x.Text)}</span></label>`).join("")
      || '<p class="empty-lookup">No clauses were returned by the API.</p>');
  }

  /* ------------------------------------------------------------------ load / collect / save */
  async function load() {
    try {
      model = normalizeKeys(await request(`${API}/premium-calc?${new URLSearchParams({ quotationId, quoteId, productId })}`));
    } catch (e) {
      notice(`Unable to load Storage Fire data: ${e.message}. Please sign in again if your session has expired.`, "error");
      return;
    }
    model.ProductId = Number(model.ProductId || productId || 0);
    ["QuotationId", "QuoteId", "ProductId", "InsuredAddress", "Mobile", "Email", "PreviousPolicyNumber", "PreviousPolicyExpiryDate", "SubjectMatterInsured",
      "CoverageDetails", "ServiceTaxRate", "FloterRate", "KcLoadRate", "SumInsuredSlab", "SpecialConditions", "Notes"].forEach(k => setVal(k, model[k]));
    setVal("InsuredName", model.InsuredName); setVal("InceptionDate", model.InceptionDate); setVal("ExpiryDate", model.ExpiryDate);
    setVal("PrevInceptionDate", model.PreviousPolicyDate); setVal("PrevExpiryDate", model.PreviousPolicyExpiryDate || (model.PreviousPolicyDate ? addDays(model.PreviousPolicyDate, 364) : ""));
    if (model.QuotationId) {
      if (!model.IsFloterPremium && n(model.FloterPremium) > 0) model.IsFloterPremium = true;
      if (n(model.FloterPremium) > 0 && n(model.TotalSumInsured) > 0) setVal("FloterRate", r2(n(model.FloterPremium) / n(model.TotalSumInsured) * 100));
      if (n(model.KcLoadPremium) > 0 && n(model.NetPremium) > 0) setVal("KcLoadRate", r2(n(model.KcLoadPremium) / n(model.NetPremium) * 100));
    }
    $id("IsFloterPremium").prop("checked", !!model.IsFloterPremium);
    String(model.SumInsuredSlab || "").split(",").map(s => s.trim()).filter(Boolean).forEach(l => $(`.slab-check[data-label="${l}"]`).prop("checked", true));

    const savedAddons = model.Addons || [];
    try {
      const lookups = normalizeKeys(await request(`${API}/lookups`));
      model.InsuranceCompanies = lookups.InsuranceCompanies || [];
      model.Addons = lookups.Addons || [];
      model.StandardClauses = lookups.StandardClauses || [];
      model.Occupancies = lookups.Occupancies || [];
      model.States = lookups.States || [];
    } catch (e) {
      notice(`Unable to load Storage Fire master data: ${e.message}`, "error");
      model.InsuranceCompanies = model.InsuranceCompanies || [];
      model.Addons = model.Addons || [];
      model.StandardClauses = model.StandardClauses || [];
      model.Occupancies = model.Occupancies || [];
      model.States = model.States || [];
    }
    fillSelect("InsuranceCompanyId", model.InsuranceCompanies, "Select company", model.InsuranceCompanyId);
    fillSelect("locOccupancy", model.Occupancies, "Select occupancy");
    fillSelect("locState", model.States, "Select state");
    $id("locZone").empty().append(new Option("Select zone", ""));
    EQ_ZONES.forEach(z => $id("locZone").append(new Option(z, z)));

    const savedById = new Map(savedAddons.map(a => [Number(addonId(a)), a]));
    addons = (model.Addons || []).map(a => {
      const saved = savedById.get(Number(addonId(a)));
      const masterValue = addonValue(a);
      return model.QuotationId
        ? { ...a, AddonId: Number(addonId(a)), AddonName: addonName(a), Selected: !!saved, Value: firstValue(addonValue(saved), masterValue), Amount: n(propertyValue(saved, ["Amount", "AddonAmount", "st_Addon_Amount"])) || n(masterValue), Rate: n(propertyValue(saved, ["Rate", "AddonRate", "st_Addon_rate", "fire_Addon_Rate"])) || n(propertyValue(a, ["Rate", "AddonRate", "fire_Addon_Rate"])) }
        : { ...a, AddonId: Number(addonId(a)), AddonName: addonName(a), Selected: true, Value: masterValue, Amount: n(masterValue), Rate: n(propertyValue(a, ["Rate", "AddonRate", "fire_Addon_Rate"])) };
    });
    claims = model.Claims || [];
    claimYears = (model.ClaimYears && model.ClaimYears.length) ? model.ClaimYears : (() => { const y = new Date().getFullYear(); return Array.from({ length: 5 }, (_, i) => `${y - 5 + i}-${y - 4 + i}`); })();
    locations = (model.Locations || []).map((x, i) => ({ ...x, LocationNo: i + 1 }));
    savedEntityName = model.EntityName || "";
    savedCompanyCodes = String(model.SelectedCompanyCodes || "").split(",").map(s => s.trim()).filter(Boolean);

    $id("quoteBadge").text(model.QuotationId ? "Existing quotation" : "New quotation");
    $id("quoteNumber").text(model.UniqueNumber ? `Unique Number: ${model.UniqueNumber}` : (model.QuoteId ? `Quote ID: ${model.QuoteId}` : ""));
    $id("saveBtn").prop("hidden", !!model.QuotationId); $id("updateBtn").prop("hidden", !model.QuotationId);
    $id("welcomeUser").text(`Welcome ${sessionStorage.getItem("userName") || sessionStorage.getItem("UserName") || ""}`.trim());

    renderAddons(); renderClauses(model.StandardClauses, model.ClausesCsv); renderClaims(); renderDeductibles(model.Deductibles);
    recalcHeader(); clearLocationForm();
    syncCompanyDropdowns(String(model.InsuredName || "").split(",").map(s => s.trim()).filter(Boolean));

    try { await loadEntities(); }
    catch (e) { notice(`Entity list could not be loaded: ${e.message}`, "error"); }
    // the saved names may be nicer than the stripped option text; keep saved Insured Name when editing
    if (model.QuotationId && model.InsuredName) setVal("InsuredName", model.InsuredName);
    await enrichLocationNames();
    closePanel();
    if (params.get("success") === "1") notice(`Quotation saved successfully.${model.UniqueNumber ? " Unique Number: " + model.UniqueNumber : ""}`, "success");
  }
  function collectModel() {
    recalcHeader();
    const m = {};
    ["InsuredName", "InsuredAddress", "Mobile", "Email", "EntityName", "EntityId", "SelectedCompanyCodes", "PreviousPolicyNumber", "InceptionDate",
      "ExpiryDate", "SubjectMatterInsured", "CoverageDetails", "SpecialConditions", "Notes"].forEach(k => m[k] = val(k) || "");
    m.Coverage = m.CoverageDetails;
    const $entity = $id("ddlListedEntityMaster");
    if ($entity.length && $entity.val()) {
      m.EntityId = String($entity.val());
      m.EntityName = String($entity.find("option:selected").text() || "").trim();
    }
    m.PreviousPolicyDate = val("PrevInceptionDate") || "";
    ["QuotationId", "QuoteId", "ProductId", "InsuranceCompanyId", "TotalSumInsured", "BuildingRate", "OdDiscount", "DiscountAmount",
      "RateAfterDiscount", "TotalFirePremium", "EarthquakeAmount", "EarthquakeRate", "EarthquakeDiscount", "EarthquakePremium",
      "StfiAmount", "StfiRate", "StfiDiscount", "StfiPremium", "Agp", "FlopRate", "FlopPremium", "NetPremium", "FloterRate", "FloterPremium",
      "KcLoadRate", "KcLoadPremium", "GrossNetPremium", "ServiceTaxRate", "ServiceTax", "PremiumPayable"].forEach(k => m[k] = n(val(k)));
    m.IsFloterPremium = isChecked("IsFloterPremium");
    m.SumInsuredSlab = $(".slab-check:checked").map(function () { return $(this).data("label"); }).get().join(", ");
    $id("SumInsuredSlab").val(m.SumInsuredSlab);
    m.ClausesCsv = $(".clause-check:checked").map(function () { return this.value; }).get().join(",");
    m.QuoteStatus = "Draft";
    m.UniqueNumber = model.UniqueNumber || "";
    m.PreviousPolicyDate = val("PrevInceptionDate");
    m.PreviousPolicyExpiryDate = val("PrevExpiryDate");
    m.ProposalPolicyInceptionDate = val("InceptionDate");
    m.ProposalPolicyExpiryDate = val("ExpiryDate");
    m.ExtraDescriptions = extraDescriptions; m.Addons = addons; m.Claims = claims;
    m.Deductibles = readDeductibles();
    m.Clauses = m.ClausesCsv ? m.ClausesCsv.split(",").filter(Boolean) : [];
    m.Locations = locations.map((x, i) => ({ ...x, LocationNo: i + 1 }));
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
      await load();
      if (!model.UniqueNumber && savedUnique) {
        model.UniqueNumber = savedUnique;
        $id("quoteNumber").text(`Unique Number: ${savedUnique}`);
      }
      const unique = model.UniqueNumber || savedUnique;
      notice(`${isUpdate ? "Storage Fire quotation updated successfully." : "Storage Fire quotation saved successfully."}${unique ? " Unique Number: " + unique : ""}`, "success");
    } catch (e) {
      notice(e.message || "Unable to save the Storage Fire quotation.", "error");
    } finally {
      $btn.prop("disabled", false).text(isUpdate ? "Update Quotation" : "Save Quotation");
    }
  }

  async function loadIarLocationRates() {
    const occupancyId = val("locOccupancy");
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
      if (r.fireRate !== undefined && (editIndex < 0 || baseOf("locRiskRate") === 0)) setBaseRate("locRiskRate", "locDiscount", r.fireRate);
      if (r.eqRate !== undefined) setBaseRate("locEqRate", "locEqDisc", r.eqRate);
      if (r.stfiRate !== undefined) setBaseRate("locStRate", "locStDisc", r.stfiRate);
      const flopRate = n(r.fireRate ?? baseOf("locRiskRate")) + n(r.eqRate ?? baseOf("locEqRate")) + n(r.stfiRate ?? baseOf("locStRate"));
      setVal("locFlopRate", flopRate.toFixed(3));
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
    $id("locOccupancy,#locStorageType").on("change", loadIarLocationRates);
    $id("InceptionDate").on("change", loadIarLocationRates);
    $id("locOccupancy").on("change", async function () {
      const id = n($(this).val());
      if (!id) return;
      try {
        const res = await request(`${API}/building-rate?buildingTypeId=${id}`);
        const rate = res ? (res.rate ?? res.Rate ?? null) : null;
        if (rate !== null && (editIndex < 0 || baseOf("locRiskRate") === 0)) { setBaseRate("locRiskRate", "locDiscount", rate); syncFlopRate(); }
        recalcLocationForm();
      } catch (e) { notice(`Unable to load risk rate: ${e.message}`, "error"); }
    });
    $id("locNo").on("change", function () {
      const idx = n($(this).val()) - 1;
      if (idx < locations.length) loadLocation(idx);
      else { $(this).val(String(Math.min(locations.length + 1, MAX_LOCATIONS))); if (idx > locations.length) notice("Locations must be added in sequence.", "info"); }
    });
    $("#locationCard").on("input change", "input,select,textarea", function () {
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
      if (d.addonSel !== undefined) { addons[d.addonSel].Selected = this.checked; syncAddonSelectAll(); }
      if (d.addonAmt !== undefined) { const s = String(t.val() || "").trim(); addons[d.addonAmt].Value = s; addons[d.addonAmt].Amount = /^[\d,]*\.?\d+$/.test(s) ? n(s) : 0; }
      if (d.addonRate !== undefined) addons[d.addonRate].Rate = n(t.val());
      recalcHeader();
    });
    $id("addonSelectAll").on("change", function () {
      const checked = this.checked;
      addons.forEach(a => { a.Selected = checked; });
      $("[data-addon-sel]").prop("checked", checked);
      syncAddonSelectAll();
      recalcHeader();
    });
    // location / claim panels
    $id("openLocationBtn").on("click", () => { clearLocationForm(); openPanel("location"); });
    $id("openClaimBtn").on("click", () => openClaimForm("", ""));
    $("#closeLocationBtn,#closeClaimBtn,#cancelClaimBtn").on("click", closePanel);
    $id("clearLocationBtn").on("click", clearLocationForm);
    $id("addExtraContentBtn").on("click", addExtraContent);
    $id("extraContentsRows").on("click", "[data-remove-extra]", function () {
      const items = readExtraContents();
      items.splice(Number($(this).data("removeExtra")), 1);
      renderExtraContents(items);
      recalcLocationForm();
    });
    $id("saveLocationBtn").on("click", saveLocation);
    $id("prevLocationBtn").on("click", () => gotoLocation(-1));
    $id("nextLocationBtn").on("click", () => gotoLocation(1));
    $id("saveClaimBtn").on("click", saveClaim);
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

    $id("addDeductibleBtn").on("click", function () {
      const $row = $(deductibleRowHtml());
      $id("deductibleRows").append($row);
      $row.find(".ded-name").trigger("focus");
    });
    $id("deductibleRows").on("click", ".ded-remove", function () {
      $(this).closest(".ded-row").remove();
    });
    $id("siList").on("change", ".si-chk", function () {
      syncSumInsuredInputs();
      recalcLocationForm();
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
    $id("generateSlipBtn").on("click", () => openSavedPage("GenerateSlip"));
    // Add To Compare / Placement Slip: always enabled (never left disabled by markup or a shared script)
    $("#addToCompareBtn,#placementSlipBtn").prop("disabled", false).removeAttr("disabled").removeAttr("data-unavailable").removeClass("disabled");
    $id("addToCompareBtn").off("click").on("click", e => { e.preventDefault(); openSavedPage("AddToCompare"); });
    $id("placementSlipBtn").off("click").on("click", e => { e.preventDefault(); openSavedPage("PlacementSlip"); });
    $id("logoutBtn").on("click", () => { sessionStorage.clear(); location.href = "/AdminLogin.html"; });
    $id("utilitiesForm").on("submit", e => e.preventDefault());
  }

  // Generate Slip / Add To Compare / Placement Slip need a saved quotation
  function openSavedPage(page) {
    const qId = Number(quoteId || val("QuoteId") || 0);
    const qnId = Number(quotationId || val("QuotationId") || 0);
    const pId = Number(productId || val("ProductId") || 0);
    if (!qId || !qnId) { notice("Please save the quotation first.", "error"); return; }
    location.href = `/Storage_Fire/${page}.html?quoteId=${encodeURIComponent(qId)}&quotationId=${encodeURIComponent(qnId)}&productId=${encodeURIComponent(pId)}`;
  }

  $(function () {
    initSelect2();
    ensureLocationNumbers();
    bindContactValidation();
    bind();
    renderDeductibles(DEFAULT_DEDUCTIBLES);
    load();
  });
})(jQuery);
