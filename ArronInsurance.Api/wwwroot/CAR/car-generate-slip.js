(function () {
    'use strict'; const $ = id => document.getElementById(id); const params = new URLSearchParams(location.search);
    const quoteId = Number(params.get('quoteId') || 0), quotationId = Number(params.get('quotationId') || 0), productId = Number(params.get('Info') || params.get('productId') || 9);
    const base = '/CARAboveGenerateSlip/'; let slip = null, recipientTimer = null;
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
    function fillRows(id, items, left, right) { $(id).innerHTML = (items || []).map(x => `<tr><td>${esc(x[left] || '')}</td><td>${esc(x[right] || '')}</td></tr>`).join(''); }
    function fillList(id, items) { $(id).innerHTML = (items || []).map(x => `<li>${esc(x)}</li>`).join(''); }
    function pick(obj, ...keys) { for (const key of keys) { const value = obj && obj[key]; if (value !== undefined && value !== null && String(value).trim() !== '') return String(value); } return ''; }
    function render(m) {
        slip = m; const uniqueNumber = pick(m, 'UniqueNumber', 'uniqueNumber', 'unique_Number'); if ($('uniqueNumber')) $('uniqueNumber').textContent = uniqueNumber || '';
        $('insuredName').textContent = m.insuredName || ''; $('address').innerHTML = esc(m.address || '').replace(/\r?\n/g, '<br>'); $('policyPeriod').textContent = m.policyPeriod || ''; $('projectPeriod').textContent = m.projectPeriod || ''; $('projectDescription').textContent = m.projectDescription || ''; $('projectCost').textContent = money(m.projectCost); $('occupancy').innerHTML = esc(m.occupancy || '').replace(/\r?\n/g, '<br>'); if ($('notesText')) $('notesText').textContent = pick(m, 'Notes', 'notes'); section('notesSection', !!pick(m, 'Notes', 'notes').trim());
        const loc = m.locations || []; $('locationsBody').innerHTML = loc.map(x => `<tr><td>${x.locationNo || ''}</td><td class="left">${esc(x.companyName)}</td><td class="left">${esc(x.occupancy)}</td><td>${esc(x.stateName)}</td><td>${esc(x.eqZone)}</td><td>${money(x.totalSI)}</td><td>${money(x.basicPremium)}</td><td>${money(x.stfiAmt)}</td><td>${money(x.eqAmt)}</td><td>${money(x.terrorismAmt)}</td><td>${money(x.totalPremium)}</td><td>${money(x.gstAmt)}</td><td>${money(x.finalPremium)}</td></tr>`).join('');
        const sums = { totalSI: m.totalSI, totalBasicPremium: m.totalBasicPremium, totalSTFI: m.totalSTFI, totalEQ: m.totalEQ, totalTerrorism: m.totalTerrorism, totalPremiumBeforeGST: m.totalPremiumBeforeGST, totalGST: m.totalGST, grandTotal: m.grandTotal }; $('totalSI').textContent = money(sums.totalSI); $('totalBasic').textContent = money(sums.totalBasicPremium); $('totalStfi').textContent = money(sums.totalSTFI); $('totalEq').textContent = money(sums.totalEQ); $('totalTerrorism').textContent = money(sums.totalTerrorism); $('totalBeforeGst').textContent = money(sums.totalPremiumBeforeGST); $('totalGst').textContent = money(sums.totalGST); $('grandTotal').textContent = money(sums.grandTotal);
        $('summaryCards').innerHTML = [['Basic Premium', sums.totalBasicPremium], ['STFI', sums.totalSTFI], ['Earthquake', sums.totalEQ], ['NatCat Total', m.totalNatCat], ['Terrorism', sums.totalTerrorism], ['Premium Before GST', sums.totalPremiumBeforeGST], ['GST', sums.totalGST], ['Grand Total', sums.grandTotal]].map((x, i) => `<div class="summary-card ${i === 7 ? 'grand-total' : ''}"><div class="label">${x[0]}</div><div class="value">₹ ${money(x[1])}</div></div>`).join(''); section('annexSection', loc.length > 0);
        $('projects').innerHTML = (m.projects || []).map(p => `<div class="claim-card"><div class="claim-card-title">${esc(p.projectName)}</div><table class="claim-table"><thead><tr><th>Sr. No.</th><th>Details</th><th>Amount (₹)</th></tr></thead><tbody>${(p.rows || []).map(r => `<tr class="${r.isTotal ? 'claim-total' : ''}"><td>${esc(r.srNo)}</td><td class="left">${esc(r.heading)}${r.remarks ? '<br>' + esc(r.remarks) : ''}</td><td>${money(r.amount)}</td></tr>`).join('')}</tbody></table></div>`).join(''); section('projectSection', (m.projects || []).length > 0);
        fillRows('addons', m.addons, 'name', 'value'); section('addonSection', (m.addons || []).length > 0); fillRows('clauses', m.clauses, 'name', 'value'); section('clauseSection', (m.clauses || []).length > 0); fillRows('deductibles', (m.deductibles || []).map(x => ({ ...x, value: pick(x, 'value', 'Value') || 'As Per Tariff' })), 'description', 'value'); section('deductibleSection', (m.deductibles || []).length > 0); fillList('specialConditions', m.specialConditions); section('specialSection', (m.specialConditions || []).length > 0); fillList('exclusions', m.exclusions); section('exclusionSection', (m.exclusions || []).length > 0);
        $('mailSubject').value = 'Engineering / Contractors All Risk (CAR) - Quotation'; $('mailBody').value = 'Dear Sir/Madam,\n\nWe request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\n\nKindly review the attached information and share your most competitive terms and conditions, including:\n\n- Scope of coverage\n- Premium\n- Deductibles\n- Key terms, conditions, warranties, and exclusions\n\nShould you require any additional information or clarification, please let us know.\n\nWe appreciate receiving your quotation at your earliest.';
    }
    async function load() { if (quoteId <= 0 || quotationId <= 0) { showError('Quote ID and Quotation ID are required. Open this page from a saved quotation.'); return; } try { const r = await fetch(base + 'Data?' + new URLSearchParams({ quoteId, quotationId, productId }), { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store' }); handleUnauthorized(r); if (!r.ok) throw new Error(await r.text() || 'Unable to load quotation.'); const m = await r.json(); render(m); if (params.get('mailsent') === 'true') { alert('Quotation has been sent to ' + (params.get('to') || 'recipient')); history.replaceState(null, '', location.pathname + '?' + new URLSearchParams({ Info: productId, quoteId, quotationId })); } if (params.get('print') === 'true') { document.querySelectorAll('.section').forEach(s => { s.classList.remove('collapsed'); s.querySelector('.content').style.display = 'block'; }); setTimeout(() => window.print(), 250); } } catch (e) { showError(e.message || 'Error loading quotation data.'); } }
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
    function closeMail() { $('mailOverlay').hidden = true; $('mailPopup').hidden = true; $('mailOverlay').setAttribute('aria-hidden', 'true'); $('mailPopup').setAttribute('aria-hidden', 'true'); document.querySelectorAll('.mail-suggestions').forEach(x => { x.hidden = true; x.replaceChildren(); }); }
    $('mailBtn').onclick = openMail; $('closeMail').onclick = closeMail; $('cancelMail').onclick = closeMail; $('mailOverlay').onclick = closeMail;
    document.addEventListener('keydown', e => { if (e.key === 'Escape' && !$('mailPopup').hidden) closeMail(); });
    const recipientCache = new Map(), recipientRequests = new Map();
    function pick(obj, ...keys) { for (const k of keys) { if (obj && obj[k] != null && String(obj[k]).trim() !== '') return String(obj[k]); } return ''; }
    // Remembers which group each To address was picked from (manual/individual picks are sent separately), same as IAR.
    const selectedRecipientGroup = new Map();
    function appendRecipients(input, addresses, groupName) { const pieces = input.value.split(/[;,]/); pieces.pop(); const existing = pieces.map(x => x.trim()).filter(Boolean); const unique = new Map();[...existing, ...addresses].forEach(address => { const v = String(address || '').trim(); if (v) unique.set(v.toLowerCase(), v); }); if (input.id === 'mailTo') (addresses || []).forEach(a => { const v = String(a || '').trim().toLowerCase(); if (v) selectedRecipientGroup.set(v, groupName ? 'group:' + String(groupName).toLowerCase() : 'individual:' + v); }); input.value = unique.size ? [...unique.values()].join('; ') + '; ' : ''; const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC'); if (box) { box.hidden = true; box.replaceChildren(); } input.focus(); }
    function renderRecipients(input, rows) {
        const box = $(input.id === 'mailTo' ? 'acListTo' : 'acListCC'); if (!box) return; box.replaceChildren();
        const normalized = (rows || []).map(x => ({ email: pick(x, 'emailAddress', 'EmailAddress', 'email', 'Email').trim(), group: pick(x, 'groupName', 'GroupName', 'group', 'Group').trim(), name: pick(x, 'displayName', 'DisplayName', 'name', 'Name').trim() })).filter(x => x.email);
        const groups = new Map(); normalized.forEach(x => { if (!x.group) return; const key = x.group.toLowerCase(); if (!groups.has(key)) groups.set(key, { name: x.group, emails: new Map() }); groups.get(key).emails.set(x.email.toLowerCase(), x.email); });
        function addOption(title, detail, emails, isGroup, groupName) { const button = document.createElement('button'); button.type = 'button'; button.className = 'mail-suggestion' + (isGroup ? ' mail-group-suggestion' : ''); button.setAttribute('role', 'option'); const strong = document.createElement('strong'); strong.textContent = title; button.appendChild(strong); const small = document.createElement('small'); small.textContent = detail; button.appendChild(small); button.addEventListener('click', () => appendRecipients(input, emails, isGroup ? groupName : '')); box.appendChild(button); }
        groups.forEach(g => addOption('Group: ' + g.name, g.emails.size + ' email recipient(s) — select to add all', [...g.emails.values()], true, g.name));
        const unique = new Map(); normalized.forEach(x => { if (!unique.has(x.email.toLowerCase())) unique.set(x.email.toLowerCase(), x); });
        unique.forEach(x => addOption(x.name ? x.name + ' <' + x.email + '>' : x.email, x.group || 'Email recipient', [x.email], false));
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

    async function getCarAttachment(action) {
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
            name: fileName || `CAR_Above_Risk_${quotationId}.${isExcel ? 'xlsx' : 'pdf'}`,
            contentType: isExcel
                ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                : 'application/pdf',
            blob
        };
    }

    function carBlobToBase64(blob) {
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

    const mailUpload = window.createMailUpload();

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
        if (!keepExcel && !keepPdf && !mailUpload.files().length) {
            setMailError('Select Excel, PDF, or at least one additional document to attach.');
            return;
        }

        const btn = $('sendMailBtn');
        btn.disabled = true;
        btn.textContent = 'Sending Email...';
        try {
            const accessToken = await getMicrosoft365AccessToken();
            const files = [];
            if (keepExcel) files.push(await getCarAttachment('ExportExcel'));
            if (keepPdf) files.push(await getCarAttachment('ExportPdf'));
            files.push(...mailUpload.files());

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
                    contentBytes: await carBlobToBase64(file.blob)
                });
            }

            // Send To recipients group-wise so each group sees only its own members (same as IAR).
            // Manually typed addresses and individual picks each get their own message.
            // CC recipients are added to each message's CC field and also get one separate [CC Copy] email
            // that lists all To addresses in its body.
            const currentTo = new Set(toEmails.map(a => a.toLowerCase()));
            const safeCcEmails = [...new Set(ccEmails.filter(a => !currentTo.has(a.toLowerCase())))];
            const recipientBatches = new Map();
            toEmails.forEach(address => {
                const normalized = address.toLowerCase();
                const batchKey = selectedRecipientGroup.get(normalized) || 'individual:' + normalized;
                if (!recipientBatches.has(batchKey)) recipientBatches.set(batchKey, []);
                const batch = recipientBatches.get(batchKey);
                if (!batch.some(x => x.toLowerCase() === normalized)) batch.push(address);
            });

            const sendGraphMessage = async message => {
                const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify({ message, saveToSentItems: true })
                });
                if (!response.ok) {
                    const detail = (await response.text().catch(() => '')).substring(0, 500);
                    throw new Error(`Microsoft 365 email sending failed (${response.status}): ${detail}`);
                }
            };

            let sentToMessages = 0;
            for (const batchEmails of recipientBatches.values()) {
                await sendGraphMessage({
                    subject,
                    body: { contentType: 'Text', content: body },
                    toRecipients: batchEmails.map(address => ({ emailAddress: { address } })),
                    ccRecipients: safeCcEmails.map(address => ({ emailAddress: { address } })),
                    bccRecipients: [],
                    attachments
                });
                sentToMessages++;
            }

            if (safeCcEmails.length) {
                const ccBody = `${body.trim()}\n\nTo Recipients Summary:\n${toEmails.join('\n')}`;
                await sendGraphMessage({
                    subject: `${subject} — To Recipients Summary`,
                    body: { contentType: 'Text', content: ccBody },
                    toRecipients: safeCcEmails.map(address => ({ emailAddress: { address } })),
                    ccRecipients: [],
                    bccRecipients: [],
                    attachments
                });
            }

            closeMail();
            selectedRecipientGroup.clear();
            const sentText = `CAR email sent in ${sentToMessages} group/individual message(s).` + (safeCcEmails.length ? ' CC recipients also received a separate To-recipients summary.' : '');
            if (window.Swal) await window.Swal.fire({ icon: 'success', title: 'Mail Sent!', text: sentText, confirmButtonColor: '#0739b8' });
            else alert(sentText);
        } catch (err) {
            console.error('CAR direct email error:', err);
            setMailError(err.message || 'Unable to send email.');
        } finally {
            btn.disabled = false;
            btn.textContent = 'Send Mail';
        }
    });
    $('backBtnLink').href = '/CAR/car-calc.html?' + new URLSearchParams({ Info: productId, quoteId, quotationId });

    load();
})();