(function () {
    'use strict'; const $ = id => document.getElementById(id); const params = new URLSearchParams(location.search);
    const quoteId = Number(params.get('quoteId') || 0), quotationId = Number(params.get('quotationId') || 0), productId = Number(params.get('productId') || 0);
    const base = '/EngineeringAboveGenerateSlip/'; let slip = null, recipientTimer = null;
    function getJwtHeaders() {
        const token = sessionStorage.getItem('authToken') || localStorage.getItem('authToken') || '';
        if (!token) throw new Error('JWT token missing. Please log in again.');
        return { Authorization: 'Bearer ' + token };
    }
    function handleUnauthorized(response) {
        if (response.status === 401) {
            sessionStorage.removeItem('authToken');
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Session expired. Please log in again.');
        }
    }
    const esc = v => String(v ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    const money = v => Number(v || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    function showError(msg) { $('errorBox').textContent = msg; $('errorBox').style.display = 'block'; window.scrollTo({ top: 0, behavior: 'smooth' }); }
    function hideError() { $('errorBox').style.display = 'none'; }
    function section(id, has) { $(id).style.display = has ? '' : 'none'; }
    window.toggleSection = function (id) { const s = $(id); if (!s) return; const content = s.querySelector('.content'), arrow = s.querySelector('.section-arrow'); const hide = getComputedStyle(content).display !== 'none'; content.style.display = hide ? 'none' : 'block'; s.classList.toggle('collapsed', hide); s.classList.toggle('expanded', !hide); if (arrow) arrow.innerHTML = hide ? '⌄' : '⌃'; };
    document.querySelectorAll('.section-head[data-toggle-section]').forEach(head => {
        head.addEventListener('click', () => window.toggleSection(head.dataset.toggleSection));
    });
    function fillRows(id, items, left, right) { $(id).innerHTML = (items || []).map(x => `<tr><td>${esc(x[left] || '')}</td><td>${esc(x[right] || '')}</td></tr>`).join(''); }
    function fillList(id, items) { $(id).innerHTML = (items || []).map(x => `<li>${esc(x)}</li>`).join(''); }
    function pick(obj, ...keys) { for (const key of keys) { const value = obj && obj[key]; if (value !== undefined && value !== null && String(value).trim() !== '') return String(value); } return ''; }
    function render(m) {
        slip = m; const uniqueNumber = pick(m, 'UniqueNumber', 'uniqueNumber', 'unique_Number'); if ($('uniqueNumber')) $('uniqueNumber').textContent = uniqueNumber || '';
        const coverage = pick(m, 'Coverage', 'coverage', 'EAR_Coverage', 'ear_Coverage', 'earCoverage');
        if ($('coverageText')) $('coverageText').textContent = coverage;
        section('coverageSection', !!coverage.trim());
        $('insuredName').textContent = m.insuredName || ''; $('address').innerHTML = esc(m.address || '').replace(/\r?\n/g, '<br>'); $('policyPeriod').textContent = m.policyPeriod || ''; $('projectPeriod').textContent = m.projectPeriod || ''; $('projectDescription').textContent = m.projectDescription || ''; $('projectCost').textContent = money(m.projectCost); $('occupancy').innerHTML = esc(m.occupancy || '').replace(/\r?\n/g, '<br>'); if ($('notesText')) $('notesText').textContent = pick(m, 'Notes', 'notes'); section('notesSection', !!pick(m, 'Notes', 'notes').trim());
        const loc = m.locations || []; $('locationsBody').innerHTML = loc.map(x => `<tr><td>${x.locationNo || ''}</td><td class="left">${esc(x.companyName)}</td><td class="left">${esc(x.occupancy)}</td><td>${esc(x.stateName)}</td><td>${esc(x.eqZone)}</td><td>${money(x.totalSI)}</td><td>${money(x.basicPremium)}</td><td>${money(x.stfiAmt)}</td><td>${money(x.eqAmt)}</td><td>${money(x.terrorismAmt)}</td><td>${money(x.totalPremium)}</td><td>${money(x.gstAmt)}</td><td>${money(x.finalPremium)}</td></tr>`).join('');
        const sums = { totalSI: m.totalSI, totalBasicPremium: m.totalBasicPremium, totalSTFI: m.totalSTFI, totalEQ: m.totalEQ, totalTerrorism: m.totalTerrorism, totalPremiumBeforeGST: m.totalPremiumBeforeGST, totalGST: m.totalGST, grandTotal: m.grandTotal }; $('totalSI').textContent = money(sums.totalSI); $('totalBasic').textContent = money(sums.totalBasicPremium); $('totalStfi').textContent = money(sums.totalSTFI); $('totalEq').textContent = money(sums.totalEQ); $('totalTerrorism').textContent = money(sums.totalTerrorism); $('totalBeforeGst').textContent = money(sums.totalPremiumBeforeGST); $('totalGst').textContent = money(sums.totalGST); $('grandTotal').textContent = money(sums.grandTotal);
        $('summaryCards').innerHTML = [['Basic Premium', sums.totalBasicPremium], ['STFI', sums.totalSTFI], ['Earthquake', sums.totalEQ], ['NatCat Total', m.totalNatCat], ['Terrorism', sums.totalTerrorism], ['Premium Before GST', sums.totalPremiumBeforeGST], ['GST', sums.totalGST], ['Grand Total', sums.grandTotal]].map((x, i) => `<div class="summary-card ${i === 7 ? 'grand-total' : ''}"><div class="label">${x[0]}</div><div class="value">₹ ${money(x[1])}</div></div>`).join(''); section('annexSection', loc.length > 0);
        $('projects').innerHTML = (m.projects || []).map(p => `<div class="claim-card"><div class="claim-card-title">${esc(p.projectName)}</div><table class="claim-table"><thead><tr><th>Sr. No.</th><th>Details</th><th>Inputs (in Cr.)</th></tr></thead><tbody>${(p.rows || []).map(r => `<tr class="${r.isTotal ? 'claim-total' : ''}"><td>${esc(r.srNo)}</td><td class="left">${esc(r.heading)}${r.remarks ? '<br>' + esc(r.remarks) : ''}</td><td>${money(r.amount)}</td></tr>`).join('')}</tbody></table></div>`).join(''); section('projectSection', (m.projects || []).length > 0);
        fillRows('addons', m.addons, 'name', 'value'); section('addonSection', (m.addons || []).length > 0); fillRows('clauses', m.clauses, 'name', 'value'); section('clauseSection', (m.clauses || []).length > 0); fillRows('deductibles', (m.deductibles || []).map(x => ({ ...x, value: pick(x, 'value', 'Value') || 'As Per Tariff' })), 'description', 'value'); section('deductibleSection', (m.deductibles || []).length > 0); fillList('specialConditions', m.specialConditions); section('specialSection', (m.specialConditions || []).length > 0); fillList('exclusions', m.exclusions); section('exclusionSection', (m.exclusions || []).length > 0);
        /* $('mailSubject').value = 'Engineering / Erection All Risk (EAR) - Quotation'; */ const baseMailSubject = 'Engineering / Erection All Risk (EAR) - Quotation';
        const subjectUniqueNumber = String(uniqueNumber || '').trim();

        $('mailSubject').value =
            subjectUniqueNumber &&
                !baseMailSubject.toLowerCase().includes(subjectUniqueNumber.toLowerCase())
                ? `${baseMailSubject} - Unique No: ${subjectUniqueNumber}`
                : baseMailSubject;

        $('mailBody').value = 'Dear Sir/Madam,\n\nWe request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\n\nKindly review the attached information and share your most competitive terms and conditions, including:\n\n- Scope of coverage\n- Premium\n- Deductibles\n- Key terms, conditions, warranties, and exclusions\n\nShould you require any additional information or clarification, please let us know.\n\nWe appreciate receiving your quotation at your earliest.';
    }
    async function load() { if (quoteId <= 0 || quotationId <= 0) { showError('Quote ID and Quotation ID are required. Open this page from a saved quotation.'); return; } try { const r = await fetch(base + 'Data?' + new URLSearchParams({ quoteId, quotationId, productId }), { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store' }); handleUnauthorized(r); if (!r.ok) throw new Error(await r.text() || 'Unable to load quotation.'); const m = await r.json(); render(m); if (params.get('mailsent') === 'true') { alert('Quotation has been sent to ' + (params.get('to') || 'recipient')); history.replaceState(null, '', location.pathname + '?' + new URLSearchParams({ quoteId, quotationId, productId })); } if (params.get('print') === 'true') { document.querySelectorAll('.section').forEach(s => { s.classList.remove('collapsed'); s.querySelector('.content').style.display = 'block'; }); setTimeout(() => window.print(), 250); } } catch (e) { showError(e.message || 'Error loading quotation data.'); } }
    async function exportFile(action) {
        if (!quoteId || !quotationId) { showError('Quote ID and Quotation ID are required.'); return; }
        try {
            const url = base + action + '?' + new URLSearchParams({ quoteId, quotationId, productId });
            const response = await fetch(url, { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store' });
            handleUnauthorized(response);
            if (!response.ok) throw new Error(`${action} failed (${response.status}).`);
            const blob = await response.blob();
            const disposition = response.headers.get('Content-Disposition') || '';
            const encodedName = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
            const plainName = /filename="?([^";]+)"?/i.exec(disposition)?.[1];
            let fileName = plainName || `${action}_${quotationId}`;
            if (encodedName) { try { fileName = decodeURIComponent(encodedName); } catch { fileName = plainName || `${action}_${quotationId}`; } }
            const objectUrl = URL.createObjectURL(blob);
            const a = document.createElement('a'); a.href = objectUrl; a.download = fileName;
            document.body.appendChild(a); a.click(); a.remove(); URL.revokeObjectURL(objectUrl);
        } catch (err) { showError(err.message || 'Export failed.'); }
    }
    $('excelBtn').onclick = () => exportFile('ExportExcel'); $('wordBtn').onclick = () => exportFile('ExportWord'); $('pdfBtn').onclick = () => exportFile('ExportPdf'); $('printBtn').onclick = () => { document.querySelectorAll('.section').forEach(s => { s.classList.remove('collapsed'); s.querySelector('.content').style.display = 'block'; }); window.print(); }; $('logoutBtn').onclick = () => { sessionStorage.removeItem('authToken'); localStorage.removeItem('authToken'); sessionStorage.clear(); location.replace('/AdminLogin.html'); };
    function setMailError(message) { const el = $('mailError'); el.textContent = message || ''; el.hidden = !message; }
    function openMail() { setMailError(''); $('mailOverlay').hidden = false; $('mailPopup').hidden = false; $('mailOverlay').setAttribute('aria-hidden', 'false'); $('mailPopup').setAttribute('aria-hidden', 'false'); $('mailTo').focus(); }
    function closeMail() { selectedRecipientGroups.mailTo.clear(); selectedRecipientGroups.mailCc.clear(); $('mailOverlay').hidden = true; $('mailPopup').hidden = true; $('mailOverlay').setAttribute('aria-hidden', 'true'); $('mailPopup').setAttribute('aria-hidden', 'true'); document.querySelectorAll('.mail-suggestions').forEach(x => { x.hidden = true; x.replaceChildren(); }); }
    // Local documents: render selected files with an individual Remove button.
    (function setupAdditionalDocuments() {
        const picker = $('additionalDocuments');
        const list = $('additionalDocumentsList');
        if (!picker || !list) return;

        let selectedFiles = [];
        const formatSize = bytes => bytes < 1024 * 1024
            ? `${(bytes / 1024).toFixed(1)} KB`
            : `${(bytes / (1024 * 1024)).toFixed(2)} MB`;

        function syncPickerFiles() {
            const transfer = new DataTransfer();
            selectedFiles.forEach(file => transfer.items.add(file));
            picker.files = transfer.files;
        }

        function renderSelectedFiles() {
            list.replaceChildren();
            if (!selectedFiles.length) {
                list.textContent = 'No additional documents selected.';
                return;
            }
            selectedFiles.forEach((file, index) => {
                const row = document.createElement('div');
                row.style.cssText = 'display:flex;align-items:center;justify-content:space-between;gap:10px;margin:6px 0;padding:7px 9px;background:#fff;border:1px solid #d9e2ec;border-radius:6px;';
                const name = document.createElement('span');
                name.style.cssText = 'min-width:0;overflow-wrap:anywhere;';
                name.textContent = `${file.name} (${formatSize(file.size)})`;
                const remove = document.createElement('button');
                remove.type = 'button';
                remove.textContent = 'Remove ✕';
                remove.setAttribute('aria-label', `Remove ${file.name}`);
                remove.style.cssText = 'flex:0 0 auto;border:0;border-radius:4px;padding:5px 9px;background:#fee2e2;color:#991b1b;cursor:pointer;';
                remove.addEventListener('click', () => {
                    selectedFiles.splice(index, 1);
                    syncPickerFiles();
                    renderSelectedFiles();
                    setMailError('');
                });
                row.append(name, remove);
                list.appendChild(row);
            });
        }

        picker.addEventListener('change', () => {
            const newlySelected = Array.from(picker.files || []);
            // Keep previously selected files when user browses again; avoid duplicate names/sizes.
            newlySelected.forEach(file => {
                const duplicate = selectedFiles.some(existing =>
                    existing.name === file.name && existing.size === file.size && existing.lastModified === file.lastModified);
                if (!duplicate) selectedFiles.push(file);
            });
            syncPickerFiles();
            renderSelectedFiles();
            setMailError('');
        });

        renderSelectedFiles();
    })();

    $('mailBtn').onclick = openMail; $('closeMail').onclick = closeMail; $('cancelMail').onclick = closeMail; $('mailOverlay').onclick = closeMail;
    document.addEventListener('keydown', e => { if (e.key === 'Escape' && !$('mailPopup').hidden) closeMail(); });
    const recipientCache = new Map(), recipientRequests = new Map();
    // Tracks which selected recipients belong to which group so different groups
    // can receive separate messages without exposing other groups' addresses.
    const selectedRecipientGroups = { mailTo: new Map(), mailCc: new Map() };
    function pick(obj, ...keys) { for (const k of keys) { if (obj && obj[k] != null && String(obj[k]).trim() !== '') return String(obj[k]); } return ''; }
    function appendRecipients(input, addresses, groupName) {
        const pieces = input.value.split(/[;,]/); pieces.pop();
        const existing = pieces.map(x => x.trim()).filter(Boolean);
        const unique = new Map();

        // Keep the original group mapping for recipients already in the input.
        existing.forEach(address => {
            const v = String(address || '').trim();
            if (v) unique.set(v.toLowerCase(), v);
        });

        // Only assign the newly selected addresses to the newly selected group.
        (addresses || []).forEach(address => {
            const v = String(address || '').trim();
            if (!v) return;
            const key = v.toLowerCase();
            unique.set(key, v);
            if (groupName) {
                selectedRecipientGroups[input.id].set(key, groupName);
            }
        });
        input.value = unique.size ? [...unique.values()].join('; ') + '; ' : '';
        const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC');
        if (box) { box.hidden = true; box.replaceChildren(); }
        input.focus();
    }
    function renderRecipients(input, rows) {
        const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC');
        if (!box) return;
        box.replaceChildren();

        // Normalize API results and support multiple addresses returned in one field.
        const normalized = [];
        (Array.isArray(rows) ? rows : []).forEach(row => {
            const rawEmails = pick(row, 'emailAddress', 'EmailAddress', 'email', 'Email');
            const group = pick(row, 'groupName', 'GroupName', 'group', 'Group').trim();
            const name = pick(row, 'displayName', 'DisplayName', 'name', 'Name').trim();

            rawEmails.split(/[;,]/).map(value => value.trim()).filter(Boolean).forEach(email => {
                if (/^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/.test(email)) {
                    normalized.push({ email, group, name });
                }
            });
        });

        const groups = new Map();
        normalized.forEach(x => {
            if (!x.group) return;
            const key = x.group.toLowerCase();
            if (!groups.has(key)) groups.set(key, { name: x.group, emails: new Map() });
            groups.get(key).emails.set(x.email.toLowerCase(), x.email);
        });

        function addOption(title, detail, emails, isGroup, groupName) {
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'mail-suggestion' + (isGroup ? ' mail-group-suggestion' : '');
            button.setAttribute('role', 'option');
            const strong = document.createElement('strong');
            strong.textContent = title;
            button.appendChild(strong);
            const small = document.createElement('small');
            small.textContent = detail;
            button.appendChild(small);
            button.addEventListener('click', () => appendRecipients(input, emails, groupName || (isGroup ? title.textContent.replace(/^Group: /, '') : '')));
            box.appendChild(button);
        }

        groups.forEach(group => {
            addOption(
                'Group: ' + group.name,
                group.emails.size + ' email recipient(s) — select to add all',
                [...group.emails.values()],
                true,
                group.name
            );
        });

        const unique = new Map();
        normalized.forEach(x => {
            const key = x.email.toLowerCase();
            if (!unique.has(key)) unique.set(key, x);
        });
        unique.forEach(x => {
            addOption(
                x.name ? x.name + ' <' + x.email + '>' : x.email,
                x.group || 'Email recipient',
                [x.email],
                false,
                'Individual:' + x.email.toLowerCase()
            );
        });

        box.hidden = box.childElementCount === 0;
    }
    async function searchRecipients(input) {
        const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC'); if (!box) return; const term = input.value.split(/[;,]/).pop().trim(); if (term.length < 2) { box.replaceChildren(); box.hidden = true; return; } const key = term.toLowerCase(); if (recipientCache.has(key)) { renderRecipients(input, recipientCache.get(key)); return; }
        const previous = recipientRequests.get(input.id); if (previous) previous.abort(); const controller = new AbortController(); recipientRequests.set(input.id, controller);
        try { const r = await fetch(base + 'email-recipients?' + new URLSearchParams({ searchTerm: term }), { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store', signal: controller.signal }); handleUnauthorized(r); if (!r.ok) throw new Error('Recipient search failed.'); const data = await r.json(); if (input.value.split(/[;,]/).pop().trim().toLowerCase() !== key) return; const rows = Array.isArray(data) ? data : []; recipientCache.set(key, rows); if (recipientCache.size > 50) recipientCache.delete(recipientCache.keys().next().value); renderRecipients(input, rows); } catch (err) { if (err.name !== 'AbortError') { box.replaceChildren(); const item = document.createElement('div'); item.className = 'mail-suggestion'; item.textContent = 'Unable to search email recipients. You can still type an email address manually.'; box.appendChild(item); box.hidden = false; } }
    }
    [['mailTo', 'acListTo'], ['mailCc', 'acListCC']].forEach(([inputId]) => $(inputId).addEventListener('input', () => { clearTimeout(recipientTimer); recipientTimer = setTimeout(() => searchRecipients($(inputId)), 250); }));
    document.addEventListener('click', e => { if (!e.target.closest('.mail-recipient-wrap')) document.querySelectorAll('.mail-suggestions').forEach(x => x.hidden = true); });
    document.querySelectorAll('[data-remove]').forEach(b => b.onclick = () => $(b.dataset.remove).checked = false);


    async function getOutlookMsal() {
        function loadScriptOnce(src) {
            return new Promise((resolve, reject) => {
                const absoluteSrc = new URL(src, location.href).href;
                const existing = [...document.scripts].find(script => script.src === absoluteSrc);
                if (existing) {
                    if (existing.dataset.loaded === 'true') return resolve();
                    existing.addEventListener('load', resolve, { once: true });
                    existing.addEventListener('error', () => reject(new Error('Could not load script: ' + src)), { once: true });
                    return;
                }
                const script = document.createElement('script');
                script.src = src;
                script.async = true;
                script.onload = () => { script.dataset.loaded = 'true'; resolve(); };
                script.onerror = () => reject(new Error('Could not load script: ' + src));
                document.head.appendChild(script);
            });
        }

        if (!window.msal) {
            await loadScriptOnce('https://cdn.jsdelivr.net/npm/@azure/msal-browser@4.25.0/lib/msal-browser.min.js');
        }
        if (!window.msal) throw new Error('MSAL Browser library did not load. Check the MSAL CDN request.');

        if (!window.msalReady && !window.msalInstance) {
            await loadScriptOnce('/js/msal-config.js?v=20261019-1');
        }
        if (window.msalReady) await window.msalReady;

        const msal = window.msalInstance;
        if (!msal || typeof msal.getAllAccounts !== 'function') {
            throw new Error('MSAL is not initialized. Check /js/msal-config.js and its Azure Entra configuration.');
        }
        return msal;
    }

    const graphScopes = ['User.Read', 'Mail.Send'];
    async function connectMicrosoft365() {
        const msal = await getOutlookMsal();
        let account = msal.getActiveAccount() || msal.getAllAccounts()[0];
        if (!account) {
            const loginResult = await msal.loginPopup({ scopes: graphScopes });
            account = loginResult.account;
        } else {
            try {
                await msal.acquireTokenSilent({ account, scopes: graphScopes });
            } catch {
                const loginResult = await msal.loginPopup({ scopes: graphScopes });
                account = loginResult.account || account;
            }
        }
        if (!account) throw new Error('Microsoft 365 sign-in was not completed.');
        msal.setActiveAccount(account);
        let tokenResult;
        try {
            tokenResult = await msal.acquireTokenSilent({ account, scopes: graphScopes });
        } catch {
            tokenResult = await msal.acquireTokenPopup({ account, scopes: graphScopes });
        }
        if (!tokenResult?.accessToken) throw new Error('Unable to obtain Microsoft Graph access token.');
        return { msal, account, accessToken: tokenResult.accessToken };
    }

    async function getMicrosoft365AccessToken() {
        const msal = await getOutlookMsal();
        const account = msal.getActiveAccount() || msal.getAllAccounts()[0];
        if (!account) {
            throw new Error('Microsoft 365 is not connected in this browser. Click Connect Microsoft 365 once, then try Send Mail again.');
        }
        try {
            const result = await msal.acquireTokenSilent({ account, scopes: graphScopes });
            if (!result?.accessToken) throw new Error('No Microsoft Graph access token was returned.');
            return result.accessToken;
        } catch (error) {
            if (error?.name === 'InteractionRequiredAuthError' || error?.errorCode === 'interaction_required' || error?.errorCode === 'consent_required') {
                throw new Error('Microsoft 365 needs authorization. Click Connect Microsoft 365, complete sign-in/consent, then send the email again.');
            }
            throw error;
        }
    }

    // Add the connection button beside Send Mail, using the same CSS classes for matching appearance.
    const sendMailButton = $('sendMailBtn');
    let connectMailButton = $('connectMicrosoft365Button');
    if (!connectMailButton && sendMailButton?.parentElement) {
        connectMailButton = document.createElement('button');
        connectMailButton.type = 'button';
        connectMailButton.id = 'connectMicrosoft365Button';
        connectMailButton.className = sendMailButton.className;
        connectMailButton.textContent = 'Connect Microsoft 365';
        sendMailButton.parentElement.insertBefore(connectMailButton, sendMailButton);
    }
    if (connectMailButton) {
        connectMailButton.addEventListener('click', async () => {
            const originalText = connectMailButton.textContent;
            connectMailButton.disabled = true;
            connectMailButton.textContent = 'Connecting...';
            setMailError('');
            try {
                const { account } = await connectMicrosoft365();
                connectMailButton.textContent = 'Microsoft 365 Connected';
                connectMailButton.title = account.username || account.name || 'Microsoft 365 connected';
            } catch (err) {
                console.error('Microsoft 365 connection error:', err);
                setMailError(err.message || 'Unable to connect Microsoft 365.');
                connectMailButton.textContent = originalText;
            } finally {
                connectMailButton.disabled = false;
            }
        });
    }

    async function getEngineeringAttachment(action) {
        const url = base + action + '?' + new URLSearchParams({ quoteId, quotationId, productId });
        const response = await fetch(url, {
            credentials: 'same-origin',
            headers: getJwtHeaders(),
            cache: 'no-store'
        });
        handleUnauthorized(response);
        if (!response.ok) throw new Error(`${action} failed (${response.status}).`);
        const blob = await response.blob();
        if (!blob.size) throw new Error(`${action} returned an empty file.`);
        const disposition = response.headers.get('Content-Disposition') || '';
        const encodedName = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
        const plainName = /filename="?([^";]+)"?/i.exec(disposition)?.[1];
        let fileName = plainName;
        if (encodedName) {
            try { fileName = decodeURIComponent(encodedName); } catch { fileName = plainName; }
        }
        const isExcel = action === 'ExportExcel';
        return {
            name: fileName || `Engineering_Above_Risk_${quotationId}.${isExcel ? 'xlsx' : 'pdf'}`,
            contentType: isExcel
                ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                : 'application/pdf',
            blob
        };
    }

    function engineeringBlobToBase64(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => {
                const result = reader.result;
                resolve(result.substring(result.indexOf(',') + 1));
            };
            reader.onerror = () => reject(new Error('Unable to read attachment.'));
            reader.readAsDataURL(blob);
        });
    }

    $('mailForm').addEventListener('submit', async e => {
        e.preventDefault();
        setMailError('');

        const to = $('mailTo').value.trim();
        const cc = $('mailCc').value.trim();
        const subject = $('mailSubject').value.trim();
        const body = $('mailBody').value;
        const emailRe = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
        const normalizeEmails = value => value.split(/[;,]/).map(x => x.trim()).filter(Boolean);
        const toEmails = normalizeEmails(to);
        const ccEmails = normalizeEmails(cc);

        if (!toEmails.length || !toEmails.every(email => emailRe.test(email))) {
            setMailError('Please enter a valid To email address or select a recipient group.');
            $('mailTo').focus();
            return;
        }
        if (!ccEmails.every(email => emailRe.test(email))) {
            setMailError('Please enter valid CC email address(es).');
            $('mailCc').focus();
            return;
        }
        const toSet = new Set(toEmails.map(email => email.toLowerCase()));
        const duplicateCc = [...new Set(ccEmails.filter(email => toSet.has(email.toLowerCase())))];
        if (duplicateCc.length) {
            setMailError(`${duplicateCc.join(', ')} ${duplicateCc.length === 1 ? 'is' : 'are'} already present in To. Please remove ${duplicateCc.length === 1 ? 'this address' : 'these addresses'} from CC.`);
            $('mailCc').focus();
            return;
        }
        if (!subject) {
            setMailError('Please enter the email subject.');
            $('mailSubject').focus();
            return;
        }
        if (!quoteId || !quotationId) {
            setMailError('Quote ID and Quotation ID are required. Reopen Generate Slip from the saved quotation.');
            return;
        }
        const keepExcel = $('keepExcel').checked;
        const keepPdf = $('keepPdf').checked;
        const additionalFiles = Array.from($('additionalDocuments')?.files || []);
        if (!keepExcel && !keepPdf && additionalFiles.length === 0) {
            setMailError('Select Excel, PDF, or at least one additional document to attach.');
            return;
        }

        const btn = $('sendMailBtn');
        btn.disabled = true;
        btn.textContent = 'Sending Email...';
        try {
            const accessToken = await getMicrosoft365AccessToken();
            const files = [];
            if (keepExcel) files.push(await getEngineeringAttachment('ExportExcel'));
            if (keepPdf) files.push(await getEngineeringAttachment('ExportPdf'));

            // Add user-selected documents from the computer to the same email.
            for (const file of additionalFiles) {
                files.push({
                    name: file.name,
                    contentType: file.type || 'application/octet-stream',
                    blob: file
                });
            }

            const totalBytes = files.reduce((total, file) => total + file.blob.size, 0);
            if (totalBytes > 2.5 * 1024 * 1024) {
                throw new Error('The selected attachments exceed 2.5 MB in total. Select one attachment or reduce the file size.');
            }

            const attachments = [];
            for (const file of files) {
                attachments.push({
                    '@odata.type': '#microsoft.graph.fileAttachment',
                    name: file.name,
                    contentType: file.contentType,
                    contentBytes: await engineeringBlobToBase64(file.blob)
                });
            }

            // Keep To privacy by sending one message per selected group.
            // Every group email includes all selected CC recipients in the real CC field,
            // so To recipients can see CC addresses and CC recipients can see each group's To list.
            const groupBuckets = new Map();
            toEmails.forEach(email => {
                const groupName = selectedRecipientGroups.mailTo.get(email.toLowerCase()) || ('Individual:' + email.toLowerCase());
                if (!groupBuckets.has(groupName)) groupBuckets.set(groupName, []);
                groupBuckets.get(groupName).push(email);
            });

            let sentCount = 0;
            for (const [groupName, groupEmails] of groupBuckets.entries()) {
                const groupEmailSet = new Set(groupEmails.map(email => email.toLowerCase()));
                const graphMessage = {
                    message: {
                        subject,
                        body: { contentType: 'Text', content: body },
                        toRecipients: groupEmails.map(address => ({ emailAddress: { address } })),
                        ccRecipients: ccEmails
                            .filter(address => !groupEmailSet.has(address.toLowerCase()))
                            .map(address => ({ emailAddress: { address } })),
                        attachments
                    },
                    saveToSentItems: true
                };

                const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify(graphMessage)
                });
                if (!response.ok) {
                    const detail = (await response.text()).substring(0, 500);
                    throw new Error(`Email failed for group "${groupName}" (${response.status}): ${detail}`);
                }
                sentCount++;
            }

            // Send CC recipients one additional summary email. Its To field contains only
            // the CC recipients (avoids duplicate delivery to the original To recipients);
            // the full original To list is shown in the message body.
            if (ccEmails.length) {
                const ccSummaryBody =
                    body +
                    '\n\n------------------------------\nAll selected To email addresses:\n' +
                    toEmails.join('\n');
                const ccSummaryMessage = {
                    message: {
                        subject,
                        body: { contentType: 'Text', content: ccSummaryBody },
                        toRecipients: ccEmails.map(address => ({ emailAddress: { address } })),
                        ccRecipients: [],
                        attachments
                    },
                    saveToSentItems: true
                };

                const ccResponse = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify(ccSummaryMessage)
                });
                if (!ccResponse.ok) {
                    const detail = (await ccResponse.text()).substring(0, 500);
                    throw new Error(`Group emails were sent, but the CC summary email failed (${ccResponse.status}): ${detail}`);
                }
            }

            closeMail();
            alert(`Email sent successfully. ${sentCount} group-wise message(s) sent to To recipients` +
                (ccEmails.length ? ' and one separate summary email sent to CC recipients with the full To address list.' : '.'));
        } catch (err) {
            console.error('Engineering direct email error:', err);
            setMailError(err.message || 'Unable to send email.');
        } finally {
            btn.disabled = false;
            btn.textContent = 'Send Mail';
        }
    });
    const companyButton = $('openInsuranceCompany');
    const companyOverlay = $('insuranceCompanyOverlay');
    const companyPopup = $('insuranceCompanyPopup');
    const companySelect = $('insuranceCompanySelect');
    const companyRecipients = $('insuranceCompanyRecipients');
    const companyStatus = $('insuranceCompanyStatus');
    const companySendButton = $('sendInsuranceCompanyRfq');

    function setCompanyStatus(message) {
        companyStatus.textContent = message || '';
        companyStatus.hidden = !message;
    }

    function insurerHeaders(json) {
        const headers = new Headers(getJwtHeaders());
        const id = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
        if (id) headers.set('X-Login-Id', id);
        if (json) headers.set('Content-Type', 'application/json');
        return headers;
    }

    async function insurerApi(url, options = {}) {
        const response = await fetch(url, {
            ...options,
            headers: insurerHeaders(options.method === 'POST'),
            cache: 'no-store',
            credentials: 'same-origin'
        });
        handleUnauthorized(response);
        const result = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error(result.message || result.title || `Request failed (${response.status}).`);
        return result;
    }

    function apiList(result) {
        return Array.isArray(result) ? result : result?.data || result?.items || result?.companies || result?.recipients || [];
    }

    async function loadInsuranceCompanies() {
        companySelect.replaceChildren(new Option('Loading insurance companies...', ''));
        try {
            const companies = apiList(await insurerApi('/api/insurance-company-rfq/companies'));
            companySelect.replaceChildren(new Option('Select Insurance Company', ''));
            companies.forEach(company => {
                const id = company.companyId ?? company.CompanyId;
                const name = company.companyName ?? company.CompanyName;
                if (id == null || !String(name || '').trim()) return;
                companySelect.appendChild(new Option(String(name).trim(), String(id)));
            });
            if (!companies.length) companySelect.replaceChildren(new Option('No insurance companies found', ''));
        } catch (error) {
            companySelect.replaceChildren(new Option('Unable to load insurance companies', ''));
            setCompanyStatus(error.message || 'Unable to load insurance companies.');
        }
    }

    function openInsuranceCompanyPopup() {
        setCompanyStatus('');
        companyOverlay.hidden = false;
        companyOverlay.setAttribute('aria-hidden', 'false');
        companyOverlay.style.display = 'block';
        companyPopup.hidden = false;
        companyPopup.style.display = 'block';
        companySelect.replaceChildren(new Option('Select Insurance Company', ''));
        companyRecipients.textContent = 'Select an insurance company first.';
        void loadInsuranceCompanies();
    }

    function closeInsuranceCompanyPopup() {
        companyPopup.hidden = true;
        companyOverlay.hidden = true;
        companyOverlay.setAttribute('aria-hidden', 'true');
        companyOverlay.style.display = 'none';
    }

    async function loadInsuranceCompanyRecipients() {
        const companyId = companySelect.value;
        companyRecipients.textContent = companyId ? 'Loading recipients...' : 'Select an insurance company first.';
        setCompanyStatus('');
        if (!companyId) return;
        try {
            const recipients = apiList(await insurerApi(`/api/insurance-company-rfq/companies/${encodeURIComponent(companyId)}/recipients`));
            companyRecipients.replaceChildren();
            if (!recipients.length) {
                companyRecipients.textContent = 'No active recipients found for this company.';
                return;
            }
            recipients.forEach(recipient => {
                const login = recipient.loginId ?? recipient.LoginId;
                const email = recipient.email ?? recipient.Email ?? recipient.loginEmail ?? recipient.LoginEmail ?? '';
                if (login == null) return;
                const label = document.createElement('label');
                label.style.cssText = 'display:flex;gap:8px;align-items:center;margin:7px 0;';
                const checkbox = document.createElement('input');
                checkbox.type = 'checkbox';
                checkbox.className = 'insurance-company-recipient';
                checkbox.value = String(login);
                checkbox.dataset.email = String(email);
                checkbox.dataset.loginName = String(recipient.userName ?? recipient.UserName ?? '');
                checkbox.dataset.loginPassword = String(recipient.loginPassword ?? recipient.LoginPassword ?? '');
                checkbox.dataset.portalUrl = String(recipient.portalUrl ?? recipient.PortalUrl ?? '');
                const text = document.createElement('span');
                text.textContent = `${checkbox.dataset.loginName || login} (${email || 'No email'})`;
                label.append(checkbox, text);
                companyRecipients.appendChild(label);
            });
            if (!companyRecipients.children.length) companyRecipients.textContent = 'No valid recipient records found.';
        } catch (error) {
            companyRecipients.textContent = 'Unable to load recipients.';
            setCompanyStatus(error.message || 'Unable to load recipients.');
        }
    }

    async function sendRfqToInsuranceCompany() {
        const selected = Array.from(companyRecipients.querySelectorAll('.insurance-company-recipient:checked'));
        const companyId = Number(companySelect.value || 0);
        const loginIds = selected.map(recipient => Number(recipient.value));
        const emails = selected.map(recipient => recipient.dataset.email.trim());
        if (!companyId) { setCompanyStatus('Please select an insurance company.'); return; }
        if (!selected.length || emails.some(email => !email)) { setCompanyStatus('Select at least one recipient with an email address.'); return; }
        if (!quoteId || !quotationId || !slip) { setCompanyStatus('Quote data is not ready. Reopen the Generate Slip page and try again.'); return; }
        if (!(Number(sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || 0) > 0)) {
            setCompanyStatus('Application session expired. Please login again.');
            return;
        }

        companySendButton.disabled = true;
        companySendButton.textContent = 'Sending...';
        setCompanyStatus('');
        try {
            const { accessToken } = await connectMicrosoft365();
            const attachments = [];
            for (const file of [await getEngineeringAttachment('ExportExcel'), await getEngineeringAttachment('ExportPdf')]) {
                attachments.push({
                    '@odata.type': '#microsoft.graph.fileAttachment',
                    name: file.name,
                    contentType: file.contentType,
                    contentBytes: await engineeringBlobToBase64(file.blob)
                });
            }
            const attachmentBytes = attachments.reduce((total, file) => total + Math.ceil(file.contentBytes.length * 3 / 4), 0);
            if (attachmentBytes > 2.5 * 1024 * 1024) throw new Error('The Excel and PDF attachments exceed 2.5 MB.');

            const quoteNumber = String(slip.uniqueNumber || slip.UniqueNumber || quoteId);
            const selectedNames = selected.map(recipient => recipient.dataset.loginName).filter(Boolean);
            const selectedPasswords = selected.map(recipient => recipient.dataset.loginPassword).filter(Boolean);
            const portalUrl = selected[0].dataset.portalUrl || '';
            const message = `Dear Insurance Company,\n\nPlease find attached the Engineering / Erection All Risk quotation for your review.\n\nQuote Number: ${quoteNumber}\nInsurance Company Portal: ${portalUrl || 'Please contact Arron Insurance Brokers for the portal link.'}\nLogin ID(s): ${selectedNames.join(', ') || 'Please contact Arron Insurance Brokers.'}\nLogin Password(s): ${selectedPasswords.join(', ') || 'Please contact Arron Insurance Brokers.'}\n\nPlease log in to the portal to review the RFQ.\n\nRegards,\nAdani Insurance`;
            const graphResponse = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                method: 'POST',
                headers: { Authorization: `Bearer ${accessToken}`, 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    message: {
                        subject: `EAR RFQ - ${quoteNumber}`,
                        body: { contentType: 'Text', content: message },
                        toRecipients: emails.map(address => ({ emailAddress: { address } })),
                        attachments
                    },
                    saveToSentItems: true
                })
            });
            if (!graphResponse.ok) throw new Error(`Microsoft Graph sendMail failed (${graphResponse.status}): ${(await graphResponse.text()).slice(0, 500)}`);

            const assigned = await insurerApi('/api/insurance-company-rfq/assign', {
                method: 'POST',
                body: JSON.stringify({ quoteId, quotationId, companyId, productCode: 'EAR', recipientLoginIds: loginIds })
            });
            if (assigned.success === false) throw new Error(assigned.message || 'Assignment could not be saved.');
            closeInsuranceCompanyPopup();
            window.alert('Engineering RFQ email sent and assignment saved successfully.');
        } catch (error) {
            console.error('Engineering Send to Insurance Company failed:', error);
            setCompanyStatus(error.message || 'Unable to send the Engineering RFQ.');
        } finally {
            companySendButton.disabled = false;
            companySendButton.innerHTML = 'Send RFQ &rarr;';
        }
    }

    if (companyButton && companyOverlay && companyPopup) {
        companyButton.addEventListener('click', openInsuranceCompanyPopup);
        $('closeInsuranceCompany').addEventListener('click', closeInsuranceCompanyPopup);
        $('cancelInsuranceCompany').addEventListener('click', closeInsuranceCompanyPopup);
        companyOverlay.addEventListener('click', event => { if (event.target === companyOverlay) closeInsuranceCompanyPopup(); });
        companySelect.addEventListener('change', loadInsuranceCompanyRecipients);
        $('insuranceCompanySelectAll').addEventListener('click', () => {
            const recipients = Array.from(companyRecipients.querySelectorAll('.insurance-company-recipient'));
            const selectAll = recipients.length > 0 && recipients.some(recipient => !recipient.checked);
            recipients.forEach(recipient => { recipient.checked = selectAll; });
        });
        companySendButton.addEventListener('click', sendRfqToInsuranceCompany);
        document.addEventListener('keydown', event => { if (event.key === 'Escape' && !companyOverlay.hidden) closeInsuranceCompanyPopup(); });
    }

    $('backBtnLink').href = '/Engineering/premium-calc.html?' + new URLSearchParams({ productId, quotationId, quoteId, Info: productId, QuotationID: quotationId, QuoteID: quoteId });

    load();
})();