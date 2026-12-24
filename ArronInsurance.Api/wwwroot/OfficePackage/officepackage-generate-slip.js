/* =============================================================================
   wwwroot/OfficePackage/officepackage-generate-slip.js
   Generate Slip page shared by Office Package and Household.
   Same layout, buttons and Microsoft 365 mail as CPM/cpm-generate-slip.js.
   ============================================================================= */
(function () {
    'use strict';

    const P = window.Package;
    if (!P) return;
    const { $, num, fmt, esc, dmy, product, api } = P;
    const quoteId = Number(P.params.get('quoteId')) || 0;
    let quotationId = Number(P.params.get('quotationId')) || 0;
    let base = '';
    let quoteNumber = '';

    document.querySelectorAll('.pkg-name').forEach(el => { el.textContent = product.short; });
    document.querySelectorAll('.pkg-title').forEach(el => { el.textContent = product.title; });

    // Token for the CPM recipient search; the package calls add it themselves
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
    }    function showError(msg) { const b = $('errorBox'); b.textContent = msg; b.hidden = false; window.scrollTo({ top: 0, behavior: 'smooth' }); }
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
    const show = (id, visible) => { $(id).hidden = !visible; };

    function riskRows(q) {
        return q.sections.map(s => {
            const si = s.items.reduce((a, i) => a + num(i.si), 0);
            const rows = s.items.map((it, i) => `<tr>
                <td>${i ? '' : `<b>Section ${s.sectionNo}</b>`}</td>
                <td>${i ? '' : `<b>${esc(s.riskName)}</b>${s.location ? `<small>${esc(s.location)}</small>` : ''}`}</td>
                <td>${!it.fileName ? '—' : it.filePath ? `<button type="button" class="pkg-file" data-path="${esc(it.filePath)}" data-name="${esc(it.fileName)}">${esc(it.fileName)}</button>` : esc(it.fileName)}</td>
                <td class="pkg-detail">${esc(it.detail)}</td>
                <td class="cpm-num">${fmt(it.si)}</td><td class="cpm-num">${num(it.rate)}</td><td class="cpm-num">${num(it.disc)}%</td>
                <td class="cpm-num">${fmt(it.finalPremium)}</td></tr>`).join('');
            const total = s.items.length > 1 || s.eqOn || s.stfiOn
                ? `<tr class="pkg-total-si"><td></td><td></td><td></td><td class="cpm-num">Total Sum Insured</td><td class="cpm-num">${fmt(si)}</td><td></td><td></td><td></td></tr>` : '';
            const peril = (label, on, rate, premium) => !on ? '' : `<tr class="pkg-peril">
                <td></td><td></td><td></td><td class="pkg-detail">Add-on: ${label}${s.districtName ? `<small>${esc(P.placeName(s))}</small>` : ''}</td>
                <td class="cpm-num">${fmt(si)}</td><td class="cpm-num">${num(rate)}</td><td class="cpm-num">0%</td><td class="cpm-num">${fmt(premium)}</td></tr>`;
            return rows + total + peril('STFI', s.stfiOn, s.stfiRate, s.stfiPremium) + peril('EQ', s.eqOn, s.eqRate, s.eqPremium);
        }).join('');
    }

    function render(q) {
        quoteNumber = q.quoteNumber;
        $('entityTitle').textContent = q.entityName ? `(${q.entityName})` : '';

        const rfq = [
            ['Quote Number', q.quoteNumber],
            ['Name of Insured', q.insuredName],
            ['Address', q.address],
            ['Additional Insured', q.additionalInsured.filter(Boolean).join('\n')],
            ['Hypothication', q.hypothication.filter(Boolean).join('\n')],
            ['Type of Policy', product.title],
            ['Policy Period', `${dmy(q.inceptionDate)} to ${dmy(q.expiryDate)}`],
            ['Insurance Company', q.insurerName]
        ].filter(([, value]) => String(value ?? '').trim() !== '');
        $('rfqBody').innerHTML = rfq.map(([label, value], i) =>
            `<tr><td class="slip-sr">${i + 1}</td><td>${esc(label)}</td><td>${esc(value).replace(/\r?\n/g, '<br>')}</td></tr>`).join('');

        $('riskBody').innerHTML = riskRows(q);
        $('riskSI').textContent = fmt(q.totalSumInsured);
        $('riskPremium').textContent = fmt(q.totalPremium);

        $('addonsBody').innerHTML = q.addons.map((a, i) =>
            `<tr><td class="slip-sr">${i + 1}</td><td>${esc(a.name)}</td><td>${esc(a.limit)}</td><td>${esc(a.remarks)}</td></tr>`).join('');
        show('addonSection', q.addons.length > 0);

        const row = (label, value, cls = '', hint = '') =>
            `<div class="cpm-total-row ${cls}"><span>${esc(label)}${hint ? `<span class="slip-hint">${esc(hint)}</span>` : ''}</span><strong>₹ ${fmt(value)}</strong></div>`;
        const rows = [row('Total Sum Insured', q.totalSumInsured), row('Basic Premium', q.basePremium)];
        if (num(q.eqPremium)) rows.push(row('Add: Earthquake', q.eqPremium));
        if (num(q.stfiPremium)) rows.push(row('Add: STFI', q.stfiPremium));
        rows.push(row('Total Premium', q.totalPremium, 'cpm-hl'));
        rows.push(row('Add: GST', q.gstAmount, '', `@ ${num(q.gstRate)}%`));
        rows.push(row('Total Payable Premium', q.premiumPayable, 'cpm-grand'));
        $('premiumBox').innerHTML = rows.join('');

        $('clausesList').innerHTML = q.clauses.map(c => `<li>${esc(c)}</li>`).join('');
        show('clauseSection', q.clauses.length > 0);

        $('excessText').textContent = q.excess || '';
        show('excessSection', !!(q.excess || '').trim());
        renumberSections();

        $('mailSubject').value = `${product.title} - Request for Quote`;
        $('mailBody').value = `Dear Sir/Madam,\n\nWe request you to kindly provide your quotation for the ${product.title} based on the enclosed information.\n\nQuote Number: ${q.quoteNumber}\nInsured: ${q.insuredName}\n\nRegards`;
    }

    $('riskBody').addEventListener('click', e => {
        const b = e.target.closest('.pkg-file');
        if (!b) return;
        P.download(`/api/package/files/${encodeURIComponent(b.dataset.path)}`, b.dataset.name).catch(err => showError(err.message));
    });

    // ── load ─────────────────────────────────────────────────────────────────
    async function load() {
        const buttons = document.querySelectorAll('.slip-actions button');
        buttons.forEach(b => { b.disabled = true; });
        try {
            if (quoteId <= 0) throw new Error('Quote ID is required. Open this page from a saved quotation.');
            const q = await api(`/api/package/quotes/${quoteId}${quotationId ? `?quotationId=${quotationId}` : ''}`);
            quotationId = q.quotationId;
            base = `/api/package/quotes/${quoteId}/${quotationId}`;
            render(q);
            $('backBtnLink').href = P.page('premium-calc', { quoteId, quotationId });
            buttons.forEach(b => { b.disabled = false; });
            await api(`${base}/mark?kind=SLIP`, { method: 'POST' });
        } catch (e) {
            showError(e.message || 'Error loading quotation data.');
        } finally {
            $('loadingBox').hidden = true;
        }
    }

    // ── exports ──────────────────────────────────────────────────────────────
    const EXTENSIONS = { excel: 'xlsx', word: 'doc', pdf: 'pdf' };
    async function fetchExport(format) {
        const blob = await (await P.request(`${base}/export/${format}`)).blob();
        if (!blob.size) throw new Error('The export returned an empty file.');
        return { blob, name: `${product.title.replace(/\s+/g, '_')}_${quoteNumber}.${EXTENSIONS[format]}` };
    }
    async function exportFile(format, btn) {
        btn.disabled = true;
        hideError();
        try {
            const { blob, name } = await fetchExport(format);
            const url = URL.createObjectURL(blob);
            const a = document.createElement('a'); a.href = url; a.download = name;
            document.body.appendChild(a); a.click(); a.remove(); setTimeout(() => URL.revokeObjectURL(url), 1000);
        } catch (err) { showError(err.message || 'Export failed.'); }
        finally { btn.disabled = false; }
    }
    $('excelBtn').onclick = e => exportFile('excel', e.currentTarget);
    $('wordBtn').onclick = e => exportFile('word', e.currentTarget);
    $('pdfBtn').onclick = e => exportFile('pdf', e.currentTarget);
    $('printBtn').onclick = () => { expandAll(); window.print(); };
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
            const r = await fetch('/CPMGenerateSlip/email-recipients?' + new URLSearchParams({ searchTerm: term }), { credentials: 'same-origin', headers: getJwtHeaders(), cache: 'no-store', signal: controller.signal });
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
            if (keepExcel) files.push({ ...(await fetchExport('excel')), contentType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });
            if (keepPdf) files.push({ ...(await fetchExport('pdf')), contentType: 'application/pdf' });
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
            const sentText = `${product.title} email sent in ${sentToMessages} group/individual message(s).` + (safeCcEmails.length ? ' CC recipients also received a separate To-recipients summary.' : '');
            if (window.Swal) await window.Swal.fire({ icon: 'success', title: 'Mail Sent!', text: sentText, confirmButtonColor: '#0739b8' });
            else alert(sentText);
        } catch (err) {
            console.error('Package slip email error:', err);
            setMailError(err.message || 'Unable to send email.');
        } finally { btn.disabled = false; btn.textContent = 'Send Mail'; }
    });

    $('backBtnLink').href = P.page('quotation');
    $('year').textContent = new Date().getFullYear();

    load();
})();