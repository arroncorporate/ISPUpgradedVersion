(() => {
  "use strict";
  const params = new URLSearchParams(location.search);
  const productId = Number(params.get("Info") || params.get("productId") || 65);
  const policyType = (params.get("policyType") || (productId === 64 ? "BLUS" : "BSUS")).toUpperCase();
  const quoteId = Number(params.get("quoteId") || params.get("quoteid") || 0);
  const $ = id => {
    const element = document.getElementById(id);
    if (!element) throw new Error(`Missing page element: ${id}`);
    return element;
  };
  const keys = object => Object.keys(object || {});
  const value = (row, ...names) => {
    const key = keys(row).find(candidate => names.some(name => candidate.toLowerCase() === name.toLowerCase()));
    return key ? row[key] : "";
  };
  const token = () => {
    let saved = localStorage.getItem("Arron-Token") || sessionStorage.getItem("Arron-Token") || sessionStorage.getItem("authToken") || localStorage.getItem("authToken");
    if (!saved) {
      for (const storage of [localStorage, sessionStorage]) {
        try {
          const user = JSON.parse(storage.getItem("LOGINUSERDATA") || "{}");
          saved = user.token || user.Token || user.accessToken || user.AccessToken;
          if (saved) break;
        } catch (_) { }
      }
    }
    return String(saved || "").replace(/^Bearer\s+/i, "").trim();
  };
  const money = amount => {
    const number = Number(amount);
    return Number.isFinite(number) ? number.toLocaleString("en-IN", { maximumFractionDigits: 2 }) : "-";
  };
  const dateTime = raw => {
    if (!raw) return { date: "-", time: "-" };
    const date = new Date(String(raw));
    if (Number.isNaN(date.getTime())) return { date: "-", time: "-" };
    return {
      date: date.toLocaleDateString("en-GB"),
      time: date.toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit", hour12: false })
    };
  };
  const showError = text => { $("message").textContent = text; $("message").hidden = !text; };
  const cell = text => { const element = document.createElement("td"); element.textContent = text; return element; };

  document.title = `${policyType} Quotation Comparison`;
  $("pageTitle").textContent = `${policyType} Quotation Comparison`;
  $("year").textContent = String(new Date().getFullYear());
  $("back").addEventListener("click", () => {
    if (history.length > 1) history.back();
    else location.href = `/BSUS_BLUS/PremiumCalc.html?Info=${productId}&policyType=${policyType}`;
  });
  $("print").addEventListener("click", () => window.print());
  $("logoutBtn").addEventListener("click", () => { sessionStorage.clear(); location.replace("/AdminLogin.html"); });

  (async () => {
    if (!quoteId) { showError("A saved quotation is required for comparison."); return; }
    try {
      const headers = new Headers({ Accept: "application/json" });
      const authToken = token();
      const loginId = sessionStorage.getItem("loginId") || sessionStorage.getItem("OTPUserID") || "";
      const loginType = sessionStorage.getItem("loginType") || sessionStorage.getItem("TempLoginType") || "";
      if (authToken) headers.set("Authorization", `Bearer ${authToken}`);
      if (loginId) headers.set("X-Login-Id", loginId);
      if (loginType) headers.set("X-Login-Type", loginType);
      const response = await fetch(`/api/bsus-blus/details/${encodeURIComponent(quoteId)}?policyType=${encodeURIComponent(policyType)}`, { credentials: "same-origin", headers });
      if (response.status === 401) { location.replace("/AdminLogin.html?reason=session-expired"); return; }
      if (!response.ok) {
        let reason = `Request failed (${response.status})`;
        try { const body = await response.json(); reason = body.message || body.detail || body.title || reason; } catch (_) { }
        throw new Error(reason);
      }
      const payload = await response.json();
      if (!Array.isArray(payload)) throw new Error("The comparison response has an invalid format.");
      const rows = payload.filter(row => row && typeof row === "object" && !Array.isArray(row));
      const insuredName = rows.length ? String(value(rows[0], "bsus_InsuredName") || "") : "";
      $("insured").textContent = insuredName ? `Insured: ${insuredName}` : "";
      $("count").textContent = `${rows.length} ${rows.length === 1 ? "quotation" : "quotations"}`;
      const premiums = rows.map(row => Number(value(row, "bsus_PayablePremium"))).filter(number => Number.isFinite(number) && number > 0);
      const lowest = premiums.length ? Math.min(...premiums) : null;
      const tbody = $("comparisonRows");
      if (!rows.length) {
        const tr = document.createElement("tr");
        const empty = cell("No quotations found.");
        empty.colSpan = 5;
        tr.append(empty);
        tbody.append(tr);
        return;
      }
      rows.forEach((row, index) => {
        const tr = document.createElement("tr");
        const premium = Number(value(row, "bsus_PayablePremium"));
        if (lowest !== null && premium === lowest) tr.classList.add("cmp-low");
        const date = dateTime(value(row, "bsus_Cdate"));
        tr.append(cell(String(index + 1)), cell(date.date), cell(date.time), cell(String(value(row, "Ins_companyName") || "-")), cell(money(premium)));
        tbody.append(tr);
      });
    } catch (error) {
      showError(error instanceof Error ? error.message : "Unable to load quotation comparison.");
    }
  })();
})();
