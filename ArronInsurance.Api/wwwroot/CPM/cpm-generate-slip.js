/* =============================================================================
   wwwroot/CPM/cpm-generate-slip.js  v20261129-1
   CPM Generate Slip page — mirrors /Engineering/generate-slip.js.
   API base: /CPMGenerateSlip  (Data, email-recipients, ExportExcel/Word/Pdf)
   Mail: Microsoft 365 via MSAL + Graph (same as Engineering).
   ============================================================================= */
(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const params = new URLSearchParams(location.search);
    const quoteId = Number(params.get('quoteId') || params.get('QuoteID') || 0);
    const quotationId = Number(params.get('quotationId') || params.get('QuotationID') || 0);
    const productId = Number(params.get('productId') || params.get('Info') || 0);
    const base = '/CPMGenerateSlip/';
    const DEFAULT_SUBJECT = "Contractor's Plant & Machinery (CPM) - Request for Quote";

    // ── helpers ──────────────────────────────────────────────────────────────
    const esc = v => String(v ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    const money = v => Number(v || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    const num = v => Number(v || 0).toLocaleString('en-IN', { maximumFractionDigits: 4 });
    const fmtDate = v => { if (!v) return ''; const d = new Date(v); if (isNaN(d) || d.getFullYear() <= 1900) return ''; return d.toLocaleDateString('en-GB'); };
    const empty = text => `<span class="slip-empty">${esc(text)}</span>`;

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
    function showError(msg) { const b = $('errorBox'); b.textContent = msg; b.hidden = false; window.scrollTo({ top: 0, behavior: 'smooth' }); }
    function hideError() { $('errorBox').hidden = true; }
    function showSection(id, visible) { $(id).hidden = !visible; }
    // Same SweetAlert2 popup as MBD / Boiler.
    const notify = (icon, text) => window.Swal ? Swal.fire({ icon, title: icon === 'success' ? 'Success' : 'Error', text }) : alert(text);
    // Visible sections are numbered 1, 2, 3 … (hidden ones are skipped).
    function renumberSections() {
        let n = 0;
        document.querySelectorAll('.slip-section').forEach(s => {
            if (s.hidden) return;
            const t = s.querySelector('.slip-toggle')?.firstChild;
            if (t && t.nodeType === 3) t.nodeValue = t.nodeValue.replace(/^\s*\d+\.\s*/, `${++n}. `);
        });
    }

    // ── collapsible sections ─────────────────────────────────────────────────
    function setCollapsed(section, collapsed) {
        section.classList.toggle('collapsed', collapsed);
        const arrow = section.querySelector('.slip-arrow');
        if (arrow) arrow.innerHTML = collapsed ? '&#8964;' : '&#8963;';
    }
    document.querySelectorAll('.slip-toggle').forEach(h => h.addEventListener('click', () => {
        const s = $(h.dataset.section); setCollapsed(s, !s.classList.contains('collapsed'));
    }));
    function expandAll() { document.querySelectorAll('.slip-section').forEach(s => setCollapsed(s, false)); }

    // ── render ───────────────────────────────────────────────────────────────
    function render(m) {
        // Heading: CPM — Generate Slip (Entity Name)
        $('entityTitle').textContent = m.entityName ? `(${m.entityName})` : '';

        // 1. Quotation details — Quote Number … Insurance Company, numbered 1..n
        const additional = (m.additionalInsured || []).filter(Boolean);
        const rfq = [
            ['Quote Number', m.quoteNumber],
            ['Name of Insured', m.insuredName],
            ['Address', m.address],
            ['Additional Insured', additional.join('\n')],
            ['Occupancy', m.occupancy],
            ['Type of Policy', m.policyType],
            ['Policy Period', m.policyPeriod],
            ['Coverage', m.coverage],
            ['Sum Insured particulars', m.sumInsuredParticulars],
            ['Insurance Company', m.insuranceCompanyName]
        ].filter(([, value]) => String(value ?? '').trim() !== '')   // hide null / empty particulars
         .map(([label, value], i) => [String(i + 1), label, value]);
        $('rfqBody').innerHTML = rfq.map(([sr, label, value]) =>
            `<tr><td class="slip-sr">${esc(sr)}</td><td>${esc(label)}</td><td>${esc(value || '').replace(/\r?\n/g, '<br>')}</td></tr>`).join('');

        // Expiry policy (uploaded on the premium calculator) — download link under Quotation Details
        const expiryUrl = m.annexureUrl || m.annexurePath || '';
        $('expiryPolicy').innerHTML = expiryUrl
            ? `📎 Expiry Policy: <a href="${esc(expiryUrl)}" target="_blank" rel="noopener" download>${esc(m.annexureFileName || 'Download file')}</a>`
            : '';
        $('expiryPolicy').hidden = !expiryUrl;

        // 2. Add-ons — selected only, name + value
        const addons = m.addons || [];
        $('addonsBody').innerHTML = addons.map((a, i) =>
            `<tr><td class="slip-sr">${i + 1}</td><td>${esc(a.name)}</td><td class="cpm-num">${money(a.value)}</td></tr>`).join('');
        showSection('addonSection', addons.length > 0);

        // 3. Premium breakdown — discount → EQ → STFI → floater → GST → payable
        const p = m.premium || {};
        const row = (label, value, cls = '', hint = '') =>
            `<div class="cpm-total-row ${cls}"><span>${esc(label)}${hint ? `<span class="slip-hint">${esc(hint)}</span>` : ''}</span><strong>₹ ${money(value)}</strong></div>`;
        const rows = [row('Total Sum Insured', p.totalSumInsured)];
        rows.push(row('Basic Premium', p.riskPremium, '', p.riskRate ? `@ ${num(p.riskRate)}‰` : ''));
        if (p.addonPremium) rows.push(row('Add-on Premium', p.addonPremium));
        if (p.discountAmount || p.discountPercent) {
            rows.push(row('Less: Discount', p.discountAmount, 'slip-less', p.discountPercent ? `@ ${num(p.discountPercent)}%` : ''));
            rows.push(row('Premium after Discount', p.afterDiscountPremium, 'cpm-hl'));
        }
        if (p.earthquakeIncluded) rows.push(row('Add: Earthquake', p.earthquakePremium, '', p.earthquakeRate ? `@ ${num(p.earthquakeRate)}‰` : ''));
        if (p.stfiIncluded) rows.push(row('Add: STFI', p.stfiPremium, '', p.stfiRate ? `@ ${num(p.stfiRate)}‰` : ''));
        rows.push(row('Total Premium', p.totalPremium, 'cpm-hl'));
        if (p.floaterIncluded || p.floaterPremium) rows.push(row('Add: Floater', p.floaterPremium, '', p.floaterPercent ? `@ ${num(p.floaterPercent)}%` : ''));
        rows.push(row('Net Premium (before GST)', p.netPremium, 'cpm-hl'));
        rows.push(row('Add: GST', p.gstAmount, '', p.gstRate ? `@ ${num(p.gstRate)}%` : ''));
        if (p.shortPeriod && p.shortPeriodPremium) rows.push(row('Short Period Premium', p.shortPeriodPremium, 'cpm-short'));
        rows.push(row('Total Payable Premium', p.payablePremium, 'cpm-grand'));
        $('premiumBox').innerHTML = rows.join('');

        // 4. Clauses
        const clauses = (m.clauses || []).filter(c => String(c.name ?? '').trim() !== '');
        $('clausesList').innerHTML = clauses.map(c => `<li>${esc(c.name)}</li>`).join('');
        showSection('clauseSection', clauses.length > 0);

        // 5. Excess — one per row; section hidden when none were added
        const excess = m.excess || [];
        $('excessBody').innerHTML = excess.map((e, i) => `<tr><td class="slip-sr">${i + 1}</td><td>${esc(e.valueOfEquipments)}</td><td>${esc(e.aogPerils) || '—'}</td><td>${esc(e.otherThanAog) || '—'}</td></tr>`).join('');
        showSection('excessSection', excess.length > 0);

        // 8. Annexure — CPM_Quotation_RiskRows; section hidden when there are no rows
        const risks = m.riskRows || [];
        $('annexBody').innerHTML = risks.map(r => `<tr><td class="slip-sr">${esc(r.srNo)}</td><td>${esc(r.location)}</td><td>${esc(r.riskDescription)}</td><td>${esc(r.riskCode)}</td><td>${esc(r.riskGroup)}</td><td>${esc(r.machineDescription)}</td><td class="slip-nowrap">${esc(r.year)}</td><td class="cpm-num">${num(r.quantity)}</td><td class="cpm-num">${money(r.sumInsured)}</td><td class="cpm-num">${num(r.rate)}</td><td class="cpm-num">${money(r.premium)}</td></tr>`).join('');
        showSection('annexSection', risks.length > 0);
        $('annexQty').textContent = num(m.annexureTotalQuantity);
        $('annexSI').textContent = money(m.annexureTotalSI);
        $('annexPremium').textContent = money(m.annexureTotalPremium);

        // 7. Claim experience — one card per company, plus consolidated
        const groups = [...(m.claimGroups || [])];
        if (m.claimConsolidated) groups.push(m.claimConsolidated);
        const pct = v => Number(v || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + '%';
        $('claimCards').innerHTML = groups.map(g => `
            <div class="slip-claim-card">
                <div class="slip-claim-title">${esc(g.companyName)}</div>
                <div class="cpm-table-scroll"><table class="slip-claim-table">
                    <thead><tr><th>Year</th><th>Premium bef. GST (₹)</th><th>Incurred Claims (₹)</th><th>Claims Ratio</th></tr></thead>
                    <tbody>${(g.rows || []).map(r => `<tr><td>${esc(r.year)}</td><td>${money(r.premium)}</td><td>${money(r.incurredClaims)}</td><td>${pct(r.claimRatio)}</td></tr>`).join('')}</tbody>
                    <tfoot><tr><td>TOTAL</td><td>${money(g.totalPremium)}</td><td>${money(g.totalIncurred)}</td><td>${pct(g.totalRatio)}</td></tr></tfoot>
                </table></div>
            </div>`).join('');
        showSection('claimSection', groups.length > 0);

        // 10. Notes
        $('notesText').textContent = m.notes || '';
        showSection('notesSection', !!(m.notes || '').trim());
        renumberSections();

        // Mail defaults
        $('mailSubject').value = m.mailSubject || DEFAULT_SUBJECT;
        $('mailBody').value = (m.mailBody || '').replace(/\r\n/g, '\n');
    }

    // ── load ─────────────────────────────────────────────────────────────────
    async function load() {
        if (quoteId <= 0 || quotationId <= 0) {
            $('loadingBox').hidden = true;
            showError('Quote ID and Quotation ID are required. Open this page from a saved CPM quotation.');
            return;
        }
        try {
            const r = await fetch(base + 'Data?' + new URLSearchParams({ quoteId, quotationId, productId }),
                { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store' });
            handleUnauthorized(r);
            if (!r.ok) {
                let msg = 'Unable to load quotation.';
                try { msg = (await r.json()).message || msg; } catch { /* plain text */ }
                throw new Error(msg);
            }
            render(await r.json());
            hideError();
            if (params.get('mailsent') === 'true') {
                notify('success', 'Quotation has been sent to ' + (params.get('to') || 'recipient'));
                history.replaceState(null, '', location.pathname + '?' + new URLSearchParams({ quoteId, quotationId, productId }));
            }
            if (params.get('print') === 'true') { expandAll(); setTimeout(() => window.print(), 250); }
        } catch (e) {
            showError(e.message || 'Error loading quotation data.');
        } finally {
            $('loadingBox').hidden = true;
        }
    }

    // ── exports ──────────────────────────────────────────────────────────────
    function fileNameFrom(response, fallback) {
        const disposition = response.headers.get('Content-Disposition') || '';
        const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
        const plain = /filename="?([^";]+)"?/i.exec(disposition)?.[1];
        if (encoded) { try { return decodeURIComponent(encoded); } catch { /* ignore */ } }
        return plain || fallback;
    }
    async function fetchExport(action) {
        const response = await fetch(base + action + '?' + new URLSearchParams({ quoteId, quotationId, productId }),
            { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store' });
        handleUnauthorized(response);
        if (!response.ok) {
            const text = await response.text();
            throw new Error(text && text.length < 200 ? text : `${action} failed (${response.status}).`);
        }
        const blob = await response.blob();
        if (!blob.size) throw new Error(`${action} returned an empty file.`);
        return { blob, name: fileNameFrom(response, `CPM_${action}_${quotationId}`) };
    }
    async function exportFile(action, btn) {
        if (!quoteId || !quotationId) { showError('Quote ID and Quotation ID are required.'); return; }
        btn.disabled = true;
        try {
            const { blob, name } = await fetchExport(action);
            const url = URL.createObjectURL(blob);
            const a = document.createElement('a'); a.href = url; a.download = name;
            document.body.appendChild(a); a.click(); a.remove(); URL.revokeObjectURL(url);
        } catch (err) { showError(err.message || 'Export failed.'); }
        finally { btn.disabled = false; }
    }
    $('excelBtn').onclick = e => exportFile('ExportExcel', e.currentTarget);
    $('wordBtn').onclick = e => exportFile('ExportWord', e.currentTarget);
    $('pdfBtn').onclick = e => exportFile('ExportPdf', e.currentTarget);
    $('printBtn').onclick = () => { expandAll(); window.print(); };
    $('logoutBtn').onclick = () => { sessionStorage.clear(); localStorage.removeItem('authToken'); location.replace('/AdminLogin.html'); };

    // ── mail popup ───────────────────────────────────────────────────────────
    function setMailError(message) { const el = $('mailError'); el.textContent = message || ''; el.hidden = !message; }
    function openMail() { setMailError(''); $('mailOverlay').hidden = false; $('mailPopup').hidden = false; $('mailOverlay').setAttribute('aria-hidden', 'false'); $('mailPopup').setAttribute('aria-hidden', 'false'); $('mailTo').focus(); }
    function closeMail() { $('mailOverlay').hidden = true; $('mailPopup').hidden = true; $('mailOverlay').setAttribute('aria-hidden', 'true'); $('mailPopup').setAttribute('aria-hidden', 'true'); document.querySelectorAll('.mail-suggestions').forEach(x => { x.hidden = true; x.replaceChildren(); }); }
    $('mailBtn').onclick = openMail; $('closeMail').onclick = closeMail; $('cancelMail').onclick = closeMail; $('mailOverlay').onclick = closeMail;
    document.addEventListener('keydown', e => { if (e.key === 'Escape' && !$('mailPopup').hidden) closeMail(); });

    // Recipient autocomplete (groups + individuals), same behaviour as Engineering
    const recipientCache = new Map(), recipientRequests = new Map(); let recipientTimer = null;
    const pick = (obj, ...keys) => { for (const k of keys) { if (obj && obj[k] != null && String(obj[k]).trim() !== '') return String(obj[k]); } return ''; };
    const boxFor = input => $(input.id === 'mailTo' ? 'acListTo' : 'acListCC');
    // Remembers which group each To address was picked from (manual/individual picks are sent separately), same as IAR.
    const selectedRecipientGroup = new Map();
    function appendRecipients(input, addresses, groupName) {
        const pieces = input.value.split(/[;,]/); pieces.pop();
        const unique = new Map();
        [...pieces.map(x => x.trim()).filter(Boolean), ...addresses].forEach(a => { const v = String(a || '').trim(); if (v) unique.set(v.toLowerCase(), v); });
        if (input.id === 'mailTo') (addresses || []).forEach(a => { const v = String(a || '').trim().toLowerCase(); if (v) selectedRecipientGroup.set(v, groupName ? 'group:' + String(groupName).toLowerCase() : 'individual:' + v); });
        input.value = unique.size ? [...unique.values()].join('; ') + '; ' : '';
        const box = boxFor(input); box.hidden = true; box.replaceChildren(); input.focus();
    }
    function renderRecipients(input, rows) {
        const box = boxFor(input); box.replaceChildren();
        const list = (rows || []).map(x => ({ email: pick(x, 'emailAddress', 'EmailAddress', 'email').trim(), group: pick(x, 'groupName', 'GroupName', 'group').trim(), name: pick(x, 'displayName', 'DisplayName', 'name').trim() })).filter(x => x.email);
        const groups = new Map();
        list.forEach(x => { if (!x.group) return; const k = x.group.toLowerCase(); if (!groups.has(k)) groups.set(k, { name: x.group, emails: new Map() }); groups.get(k).emails.set(x.email.toLowerCase(), x.email); });
        const addOption = (title, detail, emails, isGroup, groupName) => {
            const b = document.createElement('button'); b.type = 'button'; b.className = 'mail-suggestion' + (isGroup ? ' mail-group-suggestion' : ''); b.setAttribute('role', 'option');
            const s = document.createElement('strong'); s.textContent = title; b.appendChild(s);
            const sm = document.createElement('small'); sm.textContent = detail; b.appendChild(sm);
            b.addEventListener('click', () => appendRecipients(input, emails, isGroup ? groupName : '')); box.appendChild(b);
        };
        groups.forEach(g => addOption('Group: ' + g.name, g.emails.size + ' email recipient(s) — select to add all', [...g.emails.values()], true, g.name));
        const seen = new Map(); list.forEach(x => { if (!seen.has(x.email.toLowerCase())) seen.set(x.email.toLowerCase(), x); });
        seen.forEach(x => addOption(x.name ? `${x.name} <${x.email}>` : x.email, x.group || 'Email recipient', [x.email], false));
        box.hidden = box.childElementCount === 0;
    }
    async function searchRecipients(input) {
        const box = boxFor(input); const term = input.value.split(/[;,]/).pop().trim();
        if (term.length < 2) { box.replaceChildren(); box.hidden = true; return; }
        const key = term.toLowerCase();
        if (recipientCache.has(key)) { renderRecipients(input, recipientCache.get(key)); return; }
        recipientRequests.get(input.id)?.abort();
        const controller = new AbortController(); recipientRequests.set(input.id, controller);
        try {
            const r = await fetch(base + 'email-recipients?' + new URLSearchParams({ searchTerm: term }), { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store', signal: controller.signal });
            handleUnauthorized(r);
            if (!r.ok) throw new Error('Recipient search failed.');
            const data = await r.json();
            if (input.value.split(/[;,]/).pop().trim().toLowerCase() !== key) return;
            const rows = Array.isArray(data) ? data : [];
            recipientCache.set(key, rows); if (recipientCache.size > 50) recipientCache.delete(recipientCache.keys().next().value);
            renderRecipients(input, rows);
        } catch (err) {
            if (err.name !== 'AbortError') { box.replaceChildren(); const d = document.createElement('div'); d.className = 'mail-suggestion'; d.textContent = 'Unable to search email recipients. You can still type an email address manually.'; box.appendChild(d); box.hidden = false; }
        }
    }
    ['mailTo', 'mailCc'].forEach(id => $(id).addEventListener('input', () => { clearTimeout(recipientTimer); recipientTimer = setTimeout(() => searchRecipients($(id)), 250); }));
    document.addEventListener('click', e => { if (!e.target.closest('.mail-recipient-wrap')) document.querySelectorAll('.mail-suggestions').forEach(x => x.hidden = true); });

    // ── Microsoft 365 (MSAL + Graph), same as Engineering ────────────────────
    const graphScopes = ['User.Read', 'Mail.Send'];
    function loadScriptOnce(src) {
        return new Promise((resolve, reject) => {
            const abs = new URL(src, location.href).href;
            const existing = [...document.scripts].find(s => s.src === abs);
            if (existing) { if (existing.dataset.loaded === 'true' || window.msal) return resolve(); existing.addEventListener('load', resolve, { once: true }); existing.addEventListener('error', () => reject(new Error('Could not load script: ' + src)), { once: true }); return; }
            const s = document.createElement('script'); s.src = src; s.async = true;
            s.onload = () => { s.dataset.loaded = 'true'; resolve(); }; s.onerror = () => reject(new Error('Could not load script: ' + src));
            document.head.appendChild(s);
        });
    }
    async function getMsal() {
        if (!window.msal) await loadScriptOnce('https://cdn.jsdelivr.net/npm/@azure/msal-browser@4.25.0/lib/msal-browser.min.js');
        if (!window.msal) throw new Error('MSAL Browser library did not load. Check the MSAL CDN request.');
        if (!window.msalReady && !window.msalInstance) await loadScriptOnce('/js/msal-config.js?v=20261130-1');
        if (window.msalReady) await window.msalReady;
        const msal = window.msalInstance;
        if (!msal || typeof msal.getAllAccounts !== 'function') throw new Error('MSAL is not initialized. Check /js/msal-config.js and its Azure Entra configuration.');
        return msal;
    }
    async function connectMicrosoft365() {
        const msal = await getMsal();
        let account = msal.getActiveAccount() || msal.getAllAccounts()[0];
        if (!account) account = (await msal.loginPopup({ scopes: graphScopes })).account;
        else { try { await msal.acquireTokenSilent({ account, scopes: graphScopes }); } catch { account = (await msal.loginPopup({ scopes: graphScopes })).account || account; } }
        if (!account) throw new Error('Microsoft 365 sign-in was not completed.');
        msal.setActiveAccount(account);
        return account;
    }
    async function getGraphToken() {
        const msal = await getMsal();
        const account = msal.getActiveAccount() || msal.getAllAccounts()[0];
        if (!account) throw new Error('Microsoft 365 is not connected in this browser. Click Connect Microsoft 365 once, then try Send Mail again.');
        try {
            const result = await msal.acquireTokenSilent({ account, scopes: graphScopes });
            if (!result?.accessToken) throw new Error('No Microsoft Graph access token was returned.');
            return result.accessToken;
        } catch (error) {
            if (error?.name === 'InteractionRequiredAuthError' || ['interaction_required', 'consent_required'].includes(error?.errorCode))
                throw new Error('Microsoft 365 needs authorization. Click Connect Microsoft 365, complete sign-in/consent, then send the email again.');
            throw error;
        }
    }
    const connectBtn = $('connectMicrosoft365Button');
    connectBtn.addEventListener('click', async () => {
        const original = connectBtn.textContent; connectBtn.disabled = true; connectBtn.textContent = 'Connecting...';
        try { const account = await connectMicrosoft365(); connectBtn.textContent = 'Microsoft 365 Connected'; connectBtn.title = account.username || account.name || ''; }
        catch (err) { console.error('Microsoft 365 connection error:', err); showError(err.message || 'Unable to connect Microsoft 365.'); connectBtn.textContent = original; }
        finally { connectBtn.disabled = false; }
    });

    const blobToBase64 = blob => new Promise((resolve, reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve(String(reader.result).split(',')[1] || '');
        reader.onerror = () => reject(new Error('Unable to read attachment.'));
        reader.readAsDataURL(blob);
    });

    const mailUpload = window.createMailUpload();

    $('mailForm').addEventListener('submit', async e => {
        e.preventDefault(); setMailError('');
        const emailRe = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
        const split = v => v.split(/[;,]/).map(x => x.trim()).filter(Boolean);
        const toEmails = split($('mailTo').value), ccEmails = split($('mailCc').value);
        const subject = $('mailSubject').value.trim(), body = $('mailBody').value;

        if (!toEmails.length || !toEmails.every(x => emailRe.test(x))) { setMailError('Please enter a valid To email address or select a recipient group.'); $('mailTo').focus(); return; }
        if (!ccEmails.every(x => emailRe.test(x))) { setMailError('Please enter valid CC email address(es).'); $('mailCc').focus(); return; }
        const toSet = new Set(toEmails.map(x => x.toLowerCase()));
        const dup = [...new Set(ccEmails.filter(x => toSet.has(x.toLowerCase())))];
        if (dup.length) { setMailError(`${dup.join(', ')} ${dup.length === 1 ? 'is' : 'are'} already present in To. Please remove from CC.`); $('mailCc').focus(); return; }
        if (!subject) { setMailError('Please enter the email subject.'); $('mailSubject').focus(); return; }
        const keepExcel = $('keepExcel').checked, keepPdf = $('keepPdf').checked;
        if (!keepExcel && !keepPdf && !mailUpload.files().length) { setMailError('Select Excel, PDF, or at least one additional document to attach.'); return; }

        const btn = $('sendMailBtn'); btn.disabled = true; btn.textContent = 'Sending Email...';
        try {
            const accessToken = await getGraphToken();
            const files = [];
            if (keepExcel) files.push({ ...(await fetchExport('ExportExcel')), contentType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });
            if (keepPdf) files.push({ ...(await fetchExport('ExportPdf')), contentType: 'application/pdf' });
            files.push(...mailUpload.files());
            if (files.reduce((t, f) => t + f.blob.size, 0) > 2.5 * 1024 * 1024)
                throw new Error('The selected attachments exceed 2.5 MB in total. Select one attachment or reduce the file size.');

            const attachments = [];
            for (const f of files) attachments.push({ '@odata.type': '#microsoft.graph.fileAttachment', name: f.name, contentType: f.contentType, contentBytes: await blobToBase64(f.blob) });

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
                    headers: { Authorization: `Bearer ${accessToken}`, 'Content-Type': 'application/json' },
                    body: JSON.stringify({ message, saveToSentItems: true })
                });
                if (!response.ok) throw new Error(`Microsoft 365 email sending failed (${response.status}): ${(await response.text().catch(() => '')).substring(0, 500)}`);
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
            const sentText = `CPM email sent in ${sentToMessages} group/individual message(s).` + (safeCcEmails.length ? ' CC recipients also received a separate To-recipients summary.' : '');
            if (window.Swal) await window.Swal.fire({ icon: 'success', title: 'Mail Sent!', text: sentText, confirmButtonColor: '#0739b8' });
            else alert(sentText);
        } catch (err) {
            console.error('CPM slip email error:', err);
            setMailError(err.message || 'Unable to send email.');
        } finally { btn.disabled = false; btn.textContent = 'Send Mail'; }
    });

    // ── back link + footer year ──────────────────────────────────────────────
    $('backBtnLink').href = '/CPM/cpm-premium-calc.html?' + new URLSearchParams({ Info: productId, quoteId, quotationId });
    $('year').textContent = new Date().getFullYear();

    load();
})();
