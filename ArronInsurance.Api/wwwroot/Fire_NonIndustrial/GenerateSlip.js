(() => {
  'use strict';

  // ------------------------------------------------------------------
  // Query string / constants
  // ------------------------------------------------------------------
  const qs = new URLSearchParams(location.search);
  const quoteId = Number(qs.get('quoteId') || qs.get('quoteid') || 0);
  const quotationId = Number(qs.get('quotationId') || qs.get('quotationid') || 0);
  const productId = Number(qs.get('productId') || qs.get('Info') || 0);

  const api = '/api/fire-non-industrial/slip';            // ExportExcel / ExportWord / ExportPdf / SendMail
  const dataApi = '/api/fire-non-industrial/slip/data';   // slip model built on the server (names resolved, totals, claim groups)
  const recipientApi = '/GenerateSlip/email-recipients';   // same contact lookup used by IAR Send Mail
  const GRAPH_SCOPES = ['User.Read', 'Mail.Send'];
  const GRAPH_MAX_ATTACHMENT_BYTES = 2.5 * 1024 * 1024;     // Graph single-request sendMail limit
  const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
  const EXPORTS = {
    Excel: { fileName: `Fire_NonIndustrial_QuoteSlip_${quoteId}_${quotationId}.xlsx`, contentType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' },
    Word: { fileName: `Fire_NonIndustrial_QuoteSlip_${quoteId}_${quotationId}.doc`, contentType: 'application/msword' },
    Pdf: { fileName: `Fire_NonIndustrial_QuoteSlip_${quoteId}_${quotationId}.pdf`, contentType: 'application/pdf' }
  };

  // ------------------------------------------------------------------
  // Small helpers
  // ------------------------------------------------------------------
  const $ = id => document.getElementById(id);
  const enc = encodeURIComponent;
  const refQuery = () => `quoteId=${enc(quoteId)}&quotationId=${enc(quotationId)}&productId=${enc(productId)}`;
  const money = value => new Intl.NumberFormat('en-IN', { minimumFractionDigits: 0, maximumFractionDigits: 2 }).format(Number(value || 0));
  const text = (id, value) => { const el = $(id); if (el) el.textContent = value == null || value === '' ? '—' : String(value); };
  const get = (obj, ...keys) => { for (const key of keys) if (obj && obj[key] != null && obj[key] !== '') return obj[key]; return ''; };
  const cell = (tr, value, cls) => { const td = document.createElement('td'); td.textContent = value == null || value === '' ? '—' : String(value); if (cls) td.className = cls; tr.appendChild(td); return td; };
  const splitAddresses = value => String(value || '').split(/[;,]/).map(x => x.trim()).filter(Boolean);
  const isEmail = value => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value);
  const validAddresses = value => { const parts = splitAddresses(value); return parts.length > 0 && parts.every(isEmail); };

  function showMessage(message, isError) {
    const el = $('message');
    if (!el) return;
    el.textContent = message;
    el.hidden = false;
    el.classList.toggle('error', !!isError);
    el.classList.toggle('success', !isError);
    if (el.scrollIntoView) el.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  }
  const showError = message => showMessage(message, true);

  // ------------------------------------------------------------------
  // Authenticated fetch (same token lookup as IAR; token is optional here
  // so the existing Utilities endpoints keep working exactly as before)
  // ------------------------------------------------------------------
  function readStoredToken() {
    let token =
      localStorage.getItem('Arron-Token') ||
      sessionStorage.getItem('Arron-Token') ||
      sessionStorage.getItem('authToken') ||
      localStorage.getItem('authToken');

    if (!token) {
      for (const storage of [localStorage, sessionStorage]) {
        try {
          const userData = JSON.parse(storage.getItem('LOGINUSERDATA') || '{}');
          token = userData.token || userData.Token || userData.accessToken || userData.AccessToken;
          if (token) break;
        } catch (e) { /* leave existing login data untouched */ }
      }
    }
    return String(token || '').replace(/^Bearer\s+/i, '').trim();
  }

  async function apiFetch(url, options = {}) {
    const token = readStoredToken();
    const headers = new Headers(options.headers || {});
    if (token) headers.set('Authorization', `Bearer ${token}`);
    if (loginId) headers.set('X-Login-Id', loginId);
    const response = await fetch(url, { ...options, headers });
    if (response.status === 401) throw new Error('Login session expired. Please login again.');
    return response;
  }

  // ------------------------------------------------------------------
  // Page load / render
  // ------------------------------------------------------------------
  function fillList(id, items, emptyId) {
    const ul = $(id); ul.replaceChildren();
    (items || []).forEach(item => { const li = document.createElement('li'); li.textContent = typeof item === 'string' ? item : get(item, 'name', 'Name', 'value', 'Value'); ul.appendChild(li); });
    if (emptyId) $(emptyId).classList.toggle('hidden', ul.children.length > 0);
  }

  function hideTextSection(sectionId, fieldId, value) {
    text(fieldId, value);
    $(sectionId).classList.toggle('hidden', !String(value || '').trim());
  }

  async function load() {
    if (!quoteId || !quotationId) { showError('Missing quoteId or quotationId. Open this page from a saved Fire Non-Industrial quotation.'); return; }
    try {
      const response = await apiFetch(`${dataApi}?${refQuery()}`, { headers: { Accept: 'application/json' } });
      const data = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(data.message || `Unable to load quote slip (${response.status}).`);
      render(data);
    } catch (e) { showError(e.message || 'Unable to load quotation slip.'); }
  }

  function renderClaimExperience(m) {
    const container = $('claimTables');
    const message = $('claimMessage');
    if (!container || !message) return;
    container.replaceChildren();

    // Server groups the claims per company / location (with TOTAL rows), one card each.
    const companies = m.claimCompanies || m.ClaimCompanies || [];
    if (!companies.length) {
      message.textContent = 'No claim experience available for this quotation.';
      message.hidden = false;
      return;
    }
    message.hidden = true;
    companies.forEach(company => {
      const card = document.createElement('div');
      card.className = 'claim-card';
      const heading = document.createElement('h3');
      heading.className = 'claim-company-title';
      heading.textContent = get(company, 'companyName', 'CompanyName') || 'Claim Experience';
      card.appendChild(heading);

      const table = document.createElement('table');
      table.className = 'slip-table claim-table';
      const thead = document.createElement('thead');
      const hr = document.createElement('tr');
      ['Year', 'Premium bef. GST (₹)', 'Incurred claims (₹)', 'Claims Ratio'].forEach(x => {
        const th = document.createElement('th'); th.textContent = x; hr.appendChild(th);
      });
      thead.appendChild(hr); table.appendChild(thead);

      const tbody = document.createElement('tbody');
      (company.rows || company.Rows || []).forEach(item => {
        const tr = document.createElement('tr');
        if (get(item, 'isTotal', 'IsTotal') === true) tr.className = 'total-row';
        [
          get(item, 'year', 'Year'),
          money(get(item, 'premium', 'Premium')),
          money(get(item, 'incurred', 'Incurred')),
          `${Number(get(item, 'ratio', 'Ratio') || 0).toFixed(2)}%`
        ].forEach(value => { const td = document.createElement('td'); td.textContent = value; tr.appendChild(td); });
        tbody.appendChild(tr);
      });
      table.appendChild(tbody);
      const wrap = document.createElement('div');
      wrap.className = 'claim-table-wrap';
      wrap.appendChild(table);
      card.appendChild(wrap);
      container.appendChild(card);
    });
  }

  function render(m) {
    const uniqueNumber = get(m, 'uniqueNumber', 'UniqueNumber');
    document.title = `Fire Non-Industrial - Generate Slip - ${uniqueNumber || quoteId}`;

    // RFQ
    text('uniqueNumber', uniqueNumber);
    text('insuredName', get(m, 'insuredName', 'InsuredName'));
    text('insuredAddress', get(m, 'address', 'Address'));
    text('occupancy', get(m, 'occupancy', 'Occupancy'));
    text('policyPeriod', get(m, 'policyPeriod', 'PolicyPeriod'));
    text('previousPolicyNumber', get(m, 'previousPolicyNumber', 'PreviousPolicyNumber'));
    text('previousPolicyDate', get(m, 'previousPolicyDate', 'PreviousPolicyDate'));
    hideTextSection('subjectBlock', 'subjectMatterInsured', get(m, 'subjectMatter', 'SubjectMatter'));
    hideTextSection('coverageBlock', 'coverage', get(m, 'coverage', 'Coverage'));
    const totalSumInsured = Number(get(m, 'totalSumInsured', 'TotalSumInsured') || 0);
    text('sumInsured', money(totalSumInsured));
    $('sumInsuredBlock').classList.toggle('hidden', totalSumInsured <= 0);
    hideTextSection('specialPanel', 'specialConditions', get(m, 'specialConditions', 'SpecialConditions'));
    hideTextSection('notesPanel', 'notes', get(m, 'notes', 'Notes'));

    // ANNEXURE A - Location / Company, Building, Plant & Machinery, Stock, Furniture, Other Contents, Total Sum Insured, Premium Payable
    const locations = m.locations || m.Locations || [];
    const body = $('locationsBody'); body.replaceChildren();
    const sum = { b: 0, p: 0, s: 0, f: 0, o: 0, t: 0, pr: 0 };
    locations.forEach((x, i) => {
      const v = {
        b: Number(get(x, 'building', 'Building') || 0),
        p: Number(get(x, 'plantAndMachinery', 'PlantAndMachinery') || 0),
        s: Number(get(x, 'stock', 'Stock') || 0),
        f: Number(get(x, 'furniture', 'Furniture') || 0),
        o: Number(get(x, 'otherContents', 'OtherContents') || 0),
        t: Number(get(x, 'totalSumInsured', 'TotalSumInsured') || 0),
        pr: Number(get(x, 'premiumPayable', 'PremiumPayable') || 0)
      };
      Object.keys(sum).forEach(k => { sum[k] += v[k]; });
      const tr = document.createElement('tr');
      cell(tr, get(x, 'srNo', 'SrNo') || i + 1);
      cell(tr, get(x, 'companyName', 'CompanyName'), 'left');
      ['b', 'p', 's', 'f', 'o'].forEach(k => cell(tr, money(v[k]), 'num'));
      cell(tr, money(v.t), 'num total-col');
      cell(tr, money(v.pr), 'num');
      body.appendChild(tr);
    });
    $('locationsFoot').replaceChildren();
    if (locations.length) {
      const tr = document.createElement('tr');
      const label = document.createElement('th'); label.colSpan = 2; label.textContent = 'TOTAL'; tr.appendChild(label);
      ['b', 'p', 's', 'f', 'o', 't', 'pr'].forEach(k => cell(tr, money(sum[k]), 'num'));
      $('locationsFoot').appendChild(tr);
    }
    $('annexurePanel').classList.toggle('hidden', !locations.length);

    renderClaimExperience(m);

    // ADD ON COVERS - the server returns only the selected add-ons, with the name resolved from the master
    const addons = m.addons || m.Addons || []; const ab = $('addonsBody'); ab.replaceChildren();
    addons.forEach(x => {
      const tr = document.createElement('tr');
      cell(tr, get(x, 'addonName', 'AddonName'), 'left'); cell(tr, get(x, 'addonValue', 'AddonValue'), 'left');
      ab.appendChild(tr);
    });
    $('addonEmpty').classList.toggle('hidden', addons.length > 0);

    // CLAUSES - names only (the server resolves the saved clause ids)
    fillList('clausesList', m.clauses || m.Clauses, 'clauseEmpty');

    // DEDUCTIBLES - saved on the Premium Calc page (Fire_Deductible_Data)
    const deductibles = (m.deductibles || m.Deductibles || [])
      .map(x => ({ name: String(get(x, 'deductible', 'Deductible') || '').trim(), value: String(get(x, 'deductibleValue', 'DeductibleValue') || '').trim() }))
      .filter(x => x.name || x.value);
    const db = $('deductiblesBody'); db.replaceChildren();
    deductibles.forEach(x => {
      const tr = document.createElement('tr');
      cell(tr, x.name, 'left'); cell(tr, x.value, 'left');
      db.appendChild(tr);
    });
    $('deductibleEmpty').classList.toggle('hidden', deductibles.length > 0);
    const extras = m.extraDescriptions || m.ExtraDescriptions || [];
    fillList('extraList', extras);
    $('extraPanel').classList.toggle('hidden', !extras.length);

    $('mailSubject').value = `Fire Non-Industrial Quote Slip - ${get(m, 'insuredName', 'InsuredName')}`;
  }

  // ------------------------------------------------------------------
  // Export Excel / Word (authenticated download), Print / PDF
  // ------------------------------------------------------------------
  function fileNameFromDisposition(disposition, fallback) {
    if (!disposition) return fallback;
    const match = disposition.match(/filename\*=UTF-8''([^;]+)/i) || disposition.match(/filename="?([^";]+)"?/i);
    if (!match) return fallback;
    try { return decodeURIComponent(match[1].replace(/^UTF-8''/i, '')); } catch (_) { return match[1]; }
  }

  async function fetchExport(kind) {
    if (!quoteId || !quotationId) throw new Error('Quote references are missing.');
    const response = await apiFetch(`${api}/Export${kind}?${refQuery()}`, { method: 'GET', credentials: 'same-origin', cache: 'no-store' });
    if (!response.ok) {
      const details = await response.text().catch(() => '');
      throw new Error(`${kind} export failed (${response.status}). ${details.substring(0, 200)}`.trim());
    }
    const blob = await response.blob();
    if (!blob.size) throw new Error(`The ${kind} export returned an empty file.`);
    return { blob, fileName: fileNameFromDisposition(response.headers.get('Content-Disposition'), EXPORTS[kind].fileName) };
  }

  function saveBlob(blob, fileName) {
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url; link.download = fileName;
    document.body.appendChild(link); link.click(); link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  async function downloadExport(kind, button) {
    if (button.disabled) return;
    button.disabled = true; button.setAttribute('aria-busy', 'true');
    try {
      const { blob, fileName } = await fetchExport(kind);
      saveBlob(blob, fileName);
    } catch (error) {
      console.error(`Non-Industrial ${kind} export error:`, error);
      showError(error.message || 'Unable to download the file.');
    } finally {
      button.disabled = false; button.removeAttribute('aria-busy');
    }
  }

  function back() { location.href = `/Fire_NonIndustrial/PremiumCalc.html?Info=${enc(productId)}&quoteId=${enc(quoteId)}&quotationId=${enc(quotationId)}`; }

  // ------------------------------------------------------------------
  // Microsoft 365 (MSAL) - same flow as IAR Generate Slip
  // ------------------------------------------------------------------
  async function getMsal() {
    if (!window.msalReady || !window.msalInstance) throw new Error('Microsoft authentication is not initialized.');
    return window.msalReady;
  }

  async function getConnectedAccount() {
    try {
      const msal = await getMsal();
      return msal.getActiveAccount() || msal.getAllAccounts()[0] || null;
    } catch (_) { return null; }
  }

  window.connectMicrosoft365 = async function () {
    try {
      const msal = await getMsal();
      let account = msal.getActiveAccount() || msal.getAllAccounts()[0] || null;

      // First-time connection: connect the Microsoft 365 account.
      if (!account) {
        const result = await msal.loginPopup({ scopes: GRAPH_SCOPES });
        account = result.account;
        if (!account) throw new Error('Microsoft 365 account was not selected.');
        msal.setActiveAccount(account);
      } else {
        // Ensure Mail.Send authorization is available.
        try {
          await msal.acquireTokenSilent({ account, scopes: GRAPH_SCOPES });
        } catch (_) {
          const result = await msal.acquireTokenPopup({ account, scopes: GRAPH_SCOPES });
          account = result.account || account;
          msal.setActiveAccount(account);
        }
      }
      alert('Microsoft 365 connected. You can now use Send Mail.');
    } catch (error) {
      console.error('Microsoft 365 connection error:', error);
      alert('Microsoft 365 connection failed: ' + (error.message || 'Unknown error'));
    }
  };

  // ------------------------------------------------------------------
  // Send Quotation popup
  // ------------------------------------------------------------------
  let lastFocus = null;

  function setMailVisible(visible) {
    $('mailPopup').hidden = !visible;
    $('mailOverlay').hidden = !visible;
    document.body.classList.toggle('mail-open', visible);
  }

  function showMailError(message) { const el = $('mailError'); el.textContent = message; el.hidden = false; }
  function clearMailError() { const el = $('mailError'); el.textContent = ''; el.hidden = true; }

  function openMailPopup() {
    lastFocus = document.activeElement;
    clearMailError();
    setMailVisible(true);
    setTimeout(() => $('mailTo').focus(), 50);
  }

  function closeMailPopup() {
    hideSuggestions();
    setMailVisible(false);
    if (lastFocus && lastFocus.focus) lastFocus.focus();
  }

  // ---- Recipient autocomplete (To / CC) ----
  const selectedRecipientGroup = new Map();   // email -> 'group:<name>' | 'individual:<email>' (one mail per group)
  const suggestionBoxes = { mailTo: 'mailToSuggestions', mailCc: 'mailCcSuggestions' };

  function hideSuggestions() {
    Object.values(suggestionBoxes).forEach(id => { const box = $(id); if (box) { box.replaceChildren(); box.hidden = true; } });
  }

  // The fragment being typed = everything after the last separator.
  function currentFragment(value) { return String(value || '').split(/[;,]/).pop().trim(); }

  async function searchRecipients(input) {
    const box = $(suggestionBoxes[input.id]);
    if (!box) return;
    const term = currentFragment(input.value);
    if (term.length < 2 || isEmail(term)) { box.replaceChildren(); box.hidden = true; return; }

    try {
      const response = await apiFetch(`${recipientApi}?searchTerm=${enc(term)}`, { cache: 'no-store' });
      // Ignore stale answers if the user kept typing or moved to another field.
      if (!response.ok || currentFragment(input.value) !== term || document.activeElement !== input) return;
      const rows = await response.json().catch(() => []);

      const pickText = (row, ...keys) => String(get(row, ...keys) || '').trim();
      const contacts = new Map();
      const groups = new Map();

      (Array.isArray(rows) ? rows : []).forEach(row => {
        const email = pickText(row, 'emailAddress', 'EmailAddress', 'email');
        if (!email) return;
        const name = pickText(row, 'displayName', 'DisplayName', 'name') || email;
        const groupName = pickText(row, 'groupName', 'GroupName');
        const key = email.toLowerCase();
        if (!contacts.has(key)) contacts.set(key, { name, email });
        if (groupName) {
          const gKey = groupName.toLowerCase();
          if (!groups.has(gKey)) groups.set(gKey, { name: groupName, emails: new Map() });
          groups.get(gKey).emails.set(key, email);
        }
      });

      const suggestions = [];
      groups.forEach(group => {
        const emails = [...group.emails.values()];
        if (emails.length > 1) suggestions.push({ name: group.name, detail: `📁 Group · ${emails.length} email(s)`, emails, isGroup: true });
      });
      contacts.forEach(c => suggestions.push({ name: c.name, detail: `✉ ${c.email}`, emails: [c.email], isGroup: false }));

      box.replaceChildren();
      suggestions.forEach(item => {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'mail-suggestion';
        const title = document.createElement('strong'); title.textContent = item.name;
        const detail = document.createElement('small'); detail.textContent = item.detail;
        button.append(title, detail);
        // mousedown so the choice lands before the input loses focus
        button.addEventListener('mousedown', e => e.preventDefault());
        button.addEventListener('click', () => applySuggestion(input, item));
        box.appendChild(button);
      });
      box.hidden = suggestions.length === 0;
    } catch (error) {
      console.error('Recipient search failed:', error);
      box.replaceChildren(); box.hidden = true;
    }
  }

  function applySuggestion(input, item) {
    const emails = item.emails;
    emails.forEach(email => selectedRecipientGroup.set(
      email.toLowerCase(),
      item.isGroup ? `group:${item.name.toLowerCase()}` : `individual:${email.toLowerCase()}`));
    // Keep the addresses already completed, drop the fragment being searched.
    const parts = String(input.value || '').split(/[;,]/).map(x => x.trim());
    parts.pop();
    const kept = parts.filter(isEmail);
    const seen = new Set(kept.map(x => x.toLowerCase()));
    emails.forEach(email => { if (!seen.has(email.toLowerCase())) { kept.push(email); seen.add(email.toLowerCase()); } });
    input.value = kept.join('; ');
    hideSuggestions();
    input.dispatchEvent(new Event('change', { bubbles: true }));
    input.focus();
  }

  // ---- Duplicate To / CC check ----
  function duplicateCc() {
    const toSet = new Set(splitAddresses($('mailTo').value).map(x => x.toLowerCase()));
    return [...new Set(splitAddresses($('mailCc').value).filter(x => toSet.has(x.toLowerCase())))];
  }
  function duplicateMessage(list) {
    return `${list.join(', ')} ${list.length === 1 ? 'is' : 'are'} already present in To. Please remove ${list.length === 1 ? 'this address' : 'these addresses'} from CC.`;
  }
  let duplicateWarningOpen = false;
  let lastDuplicateSignature = '';
  function checkDuplicateToCc() {
    const list = duplicateCc();
    const signature = list.map(x => x.toLowerCase()).sort().join('|');
    if (!signature) { lastDuplicateSignature = ''; clearMailError(); return; }
    if (signature === lastDuplicateSignature || duplicateWarningOpen) return;
    lastDuplicateSignature = signature;
    if (window.Swal && typeof window.Swal.fire === 'function') {
      duplicateWarningOpen = true;
      window.Swal.fire({
        icon: 'warning', title: 'Duplicate Email Address', text: duplicateMessage(list),
        confirmButtonText: 'OK, I’ll Correct It', confirmButtonColor: '#0638bd', allowOutsideClick: false
      }).then(() => { duplicateWarningOpen = false; $('mailCc').focus(); }).catch(() => { duplicateWarningOpen = false; });
    } else {
      showMailError(duplicateMessage(list));
    }
  }

  // ---- Sending (same flow as IAR: Microsoft 365 / Graph, Excel + PDF + uploaded documents) ----
  const blobToBase64 = blob => new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).substring(String(reader.result).indexOf(',') + 1));
    reader.onerror = () => reject(new Error('Unable to read attachment.'));
    reader.readAsDataURL(blob);
  });

  // Optional user-selected files for the Send Mail popup
  let additionalFiles = [];
  function renderAdditionalFiles() {
    const list = $('additionalDocumentsList');
    if (!list) return;
    list.replaceChildren();
    additionalFiles.forEach((file, index) => {
      const row = document.createElement('div');
      row.className = 'additional-document-item';
      const name = document.createElement('span');
      name.className = 'additional-document-name';
      name.textContent = `${file.name} (${(file.size / 1024).toFixed(1)} KB)`;
      const remove = document.createElement('button');
      remove.type = 'button';
      remove.className = 'additional-document-remove';
      remove.textContent = 'Remove ✕';
      remove.addEventListener('click', () => { additionalFiles.splice(index, 1); renderAdditionalFiles(); });
      row.append(name, remove);
      list.appendChild(row);
    });
  }

  async function getGraphToken(account) {
    const msal = await getMsal();
    let tokenResult;
    try {
      tokenResult = await msal.acquireTokenSilent({ account, scopes: GRAPH_SCOPES });
    } catch (tokenError) {
      console.error('Silent Microsoft Graph token acquisition failed:', tokenError);
      throw new Error('Microsoft 365 authorization is required. Please connect/authorize Microsoft 365 once with the Mail.Send permission, then try again.');
    }
    if (!tokenResult || !tokenResult.accessToken) throw new Error('Unable to obtain Microsoft Graph access token.');
    return tokenResult.accessToken;
  }

  async function sendGraphMessage(accessToken, message) {
    const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
      method: 'POST',
      headers: { Authorization: 'Bearer ' + accessToken, 'Content-Type': 'application/json' },
      body: JSON.stringify({ message, saveToSentItems: true })
    });
    if (!response.ok) {
      const details = (await response.text().catch(() => '')).substring(0, 500);
      throw new Error(`Microsoft 365 email sending failed (${response.status}): ${details}`);
    }
  }

  async function submitMail(e) {
    e.preventDefault();
    clearMailError();

    const to = $('mailTo').value.trim();
    const cc = $('mailCc').value.trim();
    const subject = $('mailSubject').value.trim();
    const body = $('mailBody').value;
    const attachExcel = $('attachExcel').checked;
    const attachPdf = $('attachPdf').checked;

    if (!validAddresses(to)) { showMailError('Please enter valid recipient email addresses.'); $('mailTo').focus(); return; }
    if (cc && !validAddresses(cc)) { showMailError('Please enter valid CC email addresses.'); $('mailCc').focus(); return; }

    const duplicates = duplicateCc();
    if (duplicates.length) {
      if (window.Swal && typeof window.Swal.fire === 'function') {
        await window.Swal.fire({ icon: 'warning', title: 'Duplicate Email Address', text: duplicateMessage(duplicates),
          confirmButtonText: 'OK, I’ll Correct It', confirmButtonColor: '#0638bd', allowOutsideClick: false });
      } else {
        showMailError(duplicateMessage(duplicates));
      }
      $('mailCc').focus();
      return;
    }
    if (!subject) { showMailError('Please enter the email subject.'); $('mailSubject').focus(); return; }
    if (!attachExcel && !attachPdf && additionalFiles.length === 0) {
      showMailError('Please select Excel, PDF, or upload a document attachment.');
      return;
    }

    const sendButton = $('sendEmail');
    sendButton.disabled = true; sendButton.textContent = 'Sending Email...';
    try {
      const account = await getConnectedAccount();
      if (!account) throw new Error('Microsoft 365 is not connected in this browser. Connect your Microsoft 365 account once, then try Send Mail again.');
      const accessToken = await getGraphToken(account);

      const files = [];
      if (attachExcel) { const f = await fetchExport('Excel'); files.push({ name: f.fileName, contentType: EXPORTS.Excel.contentType, blob: f.blob }); }
      if (attachPdf) { const f = await fetchExport('Pdf'); files.push({ name: f.fileName, contentType: EXPORTS.Pdf.contentType, blob: f.blob }); }
      additionalFiles.forEach(file => files.push({ name: file.name, contentType: file.type || 'application/octet-stream', blob: file }));

      if (files.reduce((sum, f) => sum + f.blob.size, 0) > GRAPH_MAX_ATTACHMENT_BYTES) {
        throw new Error('The selected attachments together exceed 2.5 MB. Please select smaller files or send fewer attachments.');
      }

      const attachments = [];
      for (const file of files) {
        attachments.push({
          '@odata.type': '#microsoft.graph.fileAttachment',
          name: file.name,
          contentType: file.contentType,
          contentBytes: await blobToBase64(file.blob)
        });
      }

      const toEmails = splitAddresses(to);
      const ccEmails = splitAddresses(cc);
      const toSet = new Set(toEmails.map(x => x.toLowerCase()));
      const safeCcEmails = [...new Set(ccEmails.filter(x => !toSet.has(x.toLowerCase())))];
      const addr = list => list.map(address => ({ emailAddress: { address } }));

      // One mail per selected group; every individually typed/selected address gets its own mail.
      const batches = new Map();
      toEmails.forEach(address => {
        const normalized = address.toLowerCase();
        const key = selectedRecipientGroup.get(normalized) || `individual:${normalized}`;
        if (!batches.has(key)) batches.set(key, []);
        const batch = batches.get(key);
        if (!batch.some(x => x.toLowerCase() === normalized)) batch.push(address);
      });

      let sentMessages = 0;
      for (const batch of batches.values()) {
        await sendGraphMessage(accessToken, {
          subject,
          body: { contentType: 'Text', content: body },
          toRecipients: addr(batch),
          ccRecipients: addr(safeCcEmails),
          bccRecipients: [],
          attachments
        });
        sentMessages++;
      }

      // CC recipients receive one separate copy listing everyone the mail was sent to.
      if (safeCcEmails.length) {
        await sendGraphMessage(accessToken, {
          subject: `[CC Copy] ${subject}`,
          body: { contentType: 'Text', content: `${body}\n\n------------------------------\nFor reference — all To recipients selected for this email:\n${toEmails.join('; ')}` },
          toRecipients: addr(safeCcEmails),
          ccRecipients: [],
          bccRecipients: [],
          attachments
        });
      }

      closeMailPopup();
      showMessage(`Email sent successfully: ${toEmails.length} To recipient(s) across ${sentMessages} group/individual message(s)` +
        (safeCcEmails.length ? `, plus one separate CC copy to ${safeCcEmails.length} CC recipient(s).` : '.'), false);
    } catch (ex) {
      console.error('Fire Non-Industrial direct email send error:', ex);
      showMailError('Unable to send email: ' + (ex.message || 'Unknown error'));
    } finally {
      sendButton.disabled = false; sendButton.textContent = 'Send Mail';
    }
  }

  // ------------------------------------------------------------------
  // Wiring
  // ------------------------------------------------------------------
  document.querySelectorAll('.accordion-head').forEach(button => button.addEventListener('click', () => {
    const section = button.closest('.accordion');
    section.classList.toggle('open');
    button.setAttribute('aria-expanded', section.classList.contains('open') ? 'true' : 'false');
  }));

  $('backLink').href = `/Fire_NonIndustrial/PremiumCalc.html?Info=${enc(productId)}&quoteId=${enc(quoteId)}&quotationId=${enc(quotationId)}`;
  $('btnPrint').addEventListener('click', () => window.print());
  $('btnPdf').addEventListener('click', e => downloadExport('Pdf', e.currentTarget));
  $('btnExcel').addEventListener('click', e => downloadExport('Excel', e.currentTarget));
  $('btnWord').addEventListener('click', e => downloadExport('Word', e.currentTarget));
  $('connectMicrosoft365Button').addEventListener('click', () => window.connectMicrosoft365());

  const additionalInput = $('additionalDocuments');
  if (additionalInput) additionalInput.addEventListener('change', () => {
    Array.from(additionalInput.files || []).forEach(file => {
      const duplicate = additionalFiles.some(x => x.name === file.name && x.size === file.size && x.lastModified === file.lastModified);
      if (!duplicate) additionalFiles.push(file);
    });
    additionalInput.value = '';   // allow picking the same file again after removing it
    renderAdditionalFiles();
  });


  $('openMailButton').addEventListener('click', openMailPopup);
  $('mailClose').addEventListener('click', closeMailPopup);
  $('mailCancel').addEventListener('click', closeMailPopup);
  $('mailOverlay').addEventListener('click', closeMailPopup);
  $('emailForm').addEventListener('submit', submitMail);
  document.addEventListener('keydown', e => { if (e.key === 'Escape' && !$('mailPopup').hidden) closeMailPopup(); });

  ['mailTo', 'mailCc'].forEach(id => {
    const input = $(id); let timer;
    input.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(() => searchRecipients(input), 250); checkDuplicateToCc(); });
    input.addEventListener('change', checkDuplicateToCc);
    input.addEventListener('blur', () => setTimeout(() => { const box = $(suggestionBoxes[id]); if (box && document.activeElement && !box.contains(document.activeElement)) box.hidden = true; }, 150));
  });

  const year = $('year'); if (year && !year.textContent.trim()) year.textContent = new Date().getFullYear();

  load();
})();
