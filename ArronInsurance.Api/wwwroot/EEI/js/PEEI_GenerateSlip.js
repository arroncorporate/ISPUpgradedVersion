function toggle(id) {
    var section = document.getElementById(id);
    if (!section) return;

    var content = section.querySelector('.content');
    var arrow = section.querySelector('.section-arrow, .claim-section-arrow');
    if (!content || !arrow) return;

    var isHidden = window.getComputedStyle(content).display === 'none';

    if (isHidden) {
        content.style.display = 'block';
        section.classList.remove('collapsed');
        section.classList.add('expanded');
        arrow.innerHTML = '&#x2303;';
    } else {
        content.style.display = 'none';
        section.classList.remove('expanded');
        section.classList.add('collapsed');
        arrow.innerHTML = '&#x2304;';
    }
}
/* PEEIGenerateSlip.html - loads the slip from GET /api/peei/slip and fills the page. */
var SLIP = { quoteId: 0, quotationId: 0, data: null };

// ── accordion toggle (same behaviour as the inline script of the old aspx) ──
function toggle(id) {
    var section = document.getElementById(id);
    if (!section) { return; }
    var arrow = document.getElementById(id + 'Arrow');
    if (section.classList.contains('collapsed')) {
        section.classList.remove('collapsed');
        section.classList.add('expanded');
        if (arrow) { arrow.innerHTML = '&#x2303;'; }
    } else {
        section.classList.remove('expanded');
        section.classList.add('collapsed');
        if (arrow) { arrow.innerHTML = '&#x2304;'; }
    }
}

function byId(id) { return document.getElementById(id); }
function setText(id, v) { byId(id).textContent = v || ''; }
function setHtml(id, v) { byId(id).innerHTML = v || ''; }
function multiline(v) { return PEEI.esc(v).replace(/\r?\n/g, '<br />'); }
function showError(msg) { byId('lblError').textContent = msg || ''; }

document.addEventListener('DOMContentLoaded', function () {
    ensureConnectMicrosoft365Button();
    // login check removed (PEEI.requireLogin is not available / was stopping the page)

    SLIP.quoteId = parseInt(PEEI.qs('quoteId'), 10) || 0;
    SLIP.quotationId = parseInt(PEEI.qs('quotationId'), 10) || 0;
    if (!SLIP.quoteId || !SLIP.quotationId) { showError('Quote id / quotation id is missing in the URL.'); return; }

    loadSlip().then(function () {
        if (PEEI.qs('print') === '1') { printSlip(true); }
    });
});
async function loadSlip() {
    try {
        var s = await PEEI.get('/slip?quoteId=' + SLIP.quoteId + '&quotationId=' + SLIP.quotationId);
        SLIP.data = s;
        renderSlip(s);
    } catch (e) {
        showError('Error loading slip: ' + e.message);
    }
}

function renderSlip(s) {
    var e = PEEI.esc;

    // 1. RFQ
    setText('lblQuoteNumber', s.quoteNumber);
    setHtml('lblInsuredName', e(s.insuredName));
    setHtml('lblAddress', multiline(s.address));
    setHtml('lblOccupancy', (s.occupancy || []).map(e).join('<br />'));
    setText('lblPolicyType', s.policyType);
    setText('lblPolicyPeriod', s.policyPeriod);
    setText('lblSubjectMatter', s.subjectMatter);
    setHtml('lblCoverage', multiline(s.coverage));
    setText('lblSumInsured', s.sumInsured);

    // 2. Annexure A
    byId('rptLocations').innerHTML = (s.annexure || []).map(function (r) {
        return '<tr><td class="center">' + r.srNo + '</td>' +
            '<td class="company-name">' + e(r.companyName) + '</td>' +
            '<td class="address-cell">' + multiline(r.address) + '</td>' +
            '<td class="center">' + e(r.currentAssetLocation) + '</td>' +
            '<td class="amount-cell">' + e(r.sumInsured) + '</td>' +
            '<td class="center">' + e(r.unitDetails) + '</td>' +
            '<td class="center">' + e(r.installationDate) + '</td>' +
            '<td class="center">' + e(r.serialNumber) + '</td>' +
            '<td class="center">' + e(r.manufacturingYear) + '</td></tr>';
    }).join('');
    setText('lblLocGrandTotal', s.annexureTotal);

    // 3. Claim experience (one card per company)
    var cards = s.claimCards || [];
    byId('pnlClaimExperience').style.display = cards.length ? '' : 'none';
    byId('rptClaimCards').innerHTML = cards.map(function (c) {
        return '<div class="claim-card"><div class="claim-card-title">' + e(c.companyName) + '</div>' +
            '<table class="claim-table"><thead><tr><th>Year</th><th>Premium<br />in Lakhs (&#x20B9;)</th>' +
            '<th>Claims<br />in Lakhs (&#x20B9;)</th><th>Claims<br />Ratio</th><th>Incident</th></tr></thead><tbody>' +
            c.rows.map(function (r) {
                return '<tr class="' + (r.isTotal ? 'claim-total' : '') + '"><td>' + e(r.year) + '</td><td>' + e(r.premium) +
                    '</td><td>' + e(r.incurred) + '</td><td>' + e(r.ratio) + '</td><td>' + e(r.remark) + '</td></tr>';
            }).join('') + '</tbody></table></div>';
    }).join('');

    // 4. Add-on covers
    var addons = s.addons || [];
    byId('pnlAddons').style.display = addons.length ? '' : 'none';
    byId('rptAddons').innerHTML = addons.map(function (a) {
        return '<tr><td>' + e(a.addonName) + '</td><td>' + e(a.addonValue) + '</td></tr>';
    }).join('');

    // 5. Clauses
    var clauses = s.clauses || [];
    byId('pnlClauses').style.display = clauses.length ? '' : 'none';
    byId('rptClauses').innerHTML = clauses.map(function (c) { return '<div class="clause-item">' + e(c) + '</div>'; }).join('');

    // 6. Deductible
    setText('lblTheftDeductible', s.theftDeductible);
    setText('lblOtherClaimsDeductible', s.otherClaimsDeductible);

    // 7. Special conditions / 8. Note
    fillBullets('pnlSpecialConditions', 'rptSpecialConditions', s.specialConditions);
    fillBullets('pnlNotes', 'rptNotes', s.notes);
}

function fillBullets(panelId, listId, items) {
    items = items || [];
    byId(panelId).style.display = items.length ? '' : 'none';
    byId(listId).innerHTML = items.map(function (t) {
        return '<div class="special-condition-item">&#8226; ' + PEEI.esc(t) + '</div>';
    }).join('');
}

// ── Back / Print ──
function goBack() {
    location.href = PEEI_CFG.pages.master + '?Info=' + encodeURIComponent(PEEI.productId()) +
        '&quotationId=' + SLIP.quotationId + '&quoteid=' + SLIP.quoteId;
}

function printSlip(fromUrl) {
    document.querySelectorAll('.section').forEach(function (s) { s.classList.remove('collapsed'); });
    window.onafterprint = function () {
        try { history.replaceState(null, '', location.href.replace(/([?&])print=1(&|$)/, '$1').replace(/[?&]$/, '')); } catch (x) { }
    };
    setTimeout(function () { window.print(); }, 250);
}

// ── Excel / Word / PDF download ──
async function exportFile(type) {
    showError('');
    try {
        var res = await PEEI.raw('POST', '/slip/' + type, { quoteId: SLIP.quoteId, quotationId: SLIP.quotationId });
        if (!res.ok) {
            var j = null; try { j = await res.json(); } catch (x) { }
            throw new Error((j && j.message) || ('Request failed (' + res.status + ')'));
        }
        var ext = { excel: 'xlsx', word: 'docx', pdf: 'pdf' }[type];
        var a = document.createElement('a');
        a.href = URL.createObjectURL(await res.blob());
        a.download = 'PEEI_GenerateSlip_' + ((SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId) + '.' + ext;
        document.body.appendChild(a); a.click(); a.remove();
    } catch (e) { showError(e.message); }
}

// ── Mail popup ──
var MAIL = { excel: true, pdf: true };
var PEEI_UPLOADED_DOCUMENTS = [];


function ensurePeeiUploadUi() {
    var popup = byId('mailPopup');
    if (!popup || byId('peeiUploadDocuments')) return;

    var attachmentAnchor = byId('attachRowPdf') || popup.querySelector('.mail-attachments, .attachment-list, .mail-attachment-list') || popup;
    var wrapper = document.createElement('div');
    wrapper.id = 'peeiUploadDocumentsWrap';
    wrapper.style.cssText = 'margin:10px 0;padding:10px;border:1px dashed #b8cce5;border-radius:6px;background:#f8fbff;';

    var button = document.createElement('button');
    button.type = 'button';
    button.id = 'peeiUploadDocuments';
    button.textContent = '+ Browse & Upload Document';
    button.style.cssText = 'padding:8px 12px;border:1px solid #2867b2;border-radius:5px;background:#fff;color:#2867b2;font-weight:600;cursor:pointer;';

    var input = document.createElement('input');
    input.type = 'file';
    input.id = 'peeiUploadDocumentsInput';
    input.multiple = true;
    input.accept = '.pdf,.xls,.xlsx,.doc,.docx,.jpg,.jpeg,.png,.txt,.csv';
    input.hidden = true;

    var list = document.createElement('div');
    list.id = 'peeiUploadDocumentsList';
    list.style.cssText = 'display:flex;flex-direction:column;gap:5px;margin-top:8px;';

    var help = document.createElement('small');
    help.textContent = 'Select one or more documents to attach with the quotation.';
    help.style.cssText = 'display:block;margin-top:6px;color:#64748b;';

    wrapper.append(button, input, help, list);
    if (attachmentAnchor !== popup && attachmentAnchor.parentNode) {
        attachmentAnchor.parentNode.insertBefore(wrapper, attachmentAnchor.nextSibling);
    } else {
        popup.querySelector('.mail-body')?.appendChild(wrapper);
    }

    button.addEventListener('click', function () { input.click(); });
    input.addEventListener('change', function () {
        Array.from(input.files || []).forEach(function (file) {
            var key = file.name + ':' + file.size + ':' + file.lastModified;
            if (!PEEI_UPLOADED_DOCUMENTS.some(function (item) { return item.key === key; })) {
                PEEI_UPLOADED_DOCUMENTS.push({ key: key, file: file });
            }
        });
        input.value = '';
        renderPeeiUploadDocuments();
    });
}

function renderPeeiUploadDocuments() {
    var list = byId('peeiUploadDocumentsList');
    if (!list) return;
    list.replaceChildren();
    PEEI_UPLOADED_DOCUMENTS.forEach(function (item) {
        var row = document.createElement('div');
        row.style.cssText = 'display:flex;align-items:center;justify-content:space-between;gap:8px;padding:5px 8px;border:1px solid #dbe4ef;border-radius:4px;background:#fff;font-size:12px;';
        var name = document.createElement('span');
        name.textContent = item.file.name;
        name.style.cssText = 'overflow-wrap:anywhere;';
        var remove = document.createElement('button');
        remove.type = 'button';
        remove.textContent = '×';
        remove.title = 'Remove file';
        remove.style.cssText = 'border:0;background:transparent;color:#b42318;font-size:17px;font-weight:bold;cursor:pointer;';
        remove.addEventListener('click', function () {
            PEEI_UPLOADED_DOCUMENTS = PEEI_UPLOADED_DOCUMENTS.filter(function (f) { return f.key !== item.key; });
            renderPeeiUploadDocuments();
        });
        row.append(name, remove);
        list.appendChild(row);
    });
}

function openMailPopup() {
    MAIL_SELECTED_GROUPS = [];
    byId('lblMailError').textContent = '';

    var quoteNumber = String(
        (SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId || ''
    ).trim();

    var baseMailSubject = 'Request for Quotation - PEEI';

    byId('txtMailSubject').value =
        quoteNumber &&
            !baseMailSubject.toLowerCase().includes(quoteNumber.toLowerCase())
            ? baseMailSubject + ' - Quote No: ' + quoteNumber
            : baseMailSubject;


    // attachment names = the same files that are downloaded / sent, e.g. PEEI_GenerateSlip_2026RE61L0PEEI6868.xlsx
    var key = String((SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId).replace(/[^A-Za-z0-9_-]/g, '');
    [['Excel', 'xlsx'], ['Pdf', 'pdf']].forEach(function (t) {
        var sp = document.querySelector('#attachRow' + t[0] + ' span');
        if (sp) { sp.innerHTML = '&#x1F4CE;&nbsp; PEEI_GenerateSlip_' + key + '.' + t[1]; }
    });
    byId('mailOverlay').style.display = 'block';
    byId('mailPopup').style.display = 'block';
    ensurePeeiUploadUi();
    renderPeeiUploadDocuments();
    document.body.classList.add('mail-popup-open');
    ensureConnectMicrosoft365Button();
    initMailRecipientSearch();
    setTimeout(function () { byId('txtMailTo').focus(); }, 50);
    return false;
}

function closeMailPopup() {
    resetMailRecipientSearch();
    MAIL_SELECTED_GROUPS = [];
    byId('mailOverlay').style.display = 'none';
    byId('mailPopup').style.display = 'none';
    byId('mailLoadingOverlay').style.display = 'none';
    document.body.classList.remove('mail-popup-open');
}

function removeAttachment(type) {
    byId('attachRow' + type).style.display = 'none';
    MAIL[type.toLowerCase()] = false;
    return false;
}

// async function sendMail() {
//     var to = byId('txtMailTo').value.trim().replace(/[;,]\s*$/, '');
//     var cc = byId('txtMailCC').value.trim().replace(/[;,]\s*$/, '');
//     byId('lblMailError').textContent = '';
//     if (!to) { byId('lblMailError').textContent = 'Recipient email is required. Enter an email address or select a group.'; return; }

//     byId('mailLoadingOverlay').style.display = 'flex';
//     try {
//         await PEEI.post('/slip/mail', {
//             quoteId: SLIP.quoteId, quotationId: SLIP.quotationId, to: to, cc: cc,
//             subject: byId('txtMailSubject').value.trim(), body: byId('txtMailBody').value,
//             attachExcel: MAIL.excel, attachPdf: MAIL.pdf
//         });
//         closeMailPopup();
//         var msg = 'PEEI Quotation has been sent to ' + to;
//         if (window.Swal) { Swal.fire({ icon: 'success', title: 'Mail Sent!', text: msg, confirmButtonColor: '#0638bd' }); }
//         else { alert(msg); }
//     } catch (e) {
//         byId('mailLoadingOverlay').style.display = 'none';
//         byId('lblMailError').textContent = 'Failed to send mail: ' + e.message;
//     }
// } hz

function validAddresses(value) {
    if (!value || !value.trim()) return false;

    var emails = value
        .split(/[;,]/)
        .map(function (email) {
            return email.trim();
        })
        .filter(Boolean);

    if (emails.length === 0) return false;

    var emailRegex = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;

    return emails.every(function (email) {
        return emailRegex.test(email);
    });
}


async function getMicrosoft365MailToken(interactive) {
    function loadScriptOnce(src) {
        return new Promise(function (resolve, reject) {
            var absolute = new URL(src, location.href).href;
            var existing = Array.prototype.find.call(document.scripts, function (script) {
                return script.src === absolute;
            });
            if (existing) {
                if (existing.dataset.loaded === 'true' || window.msal) { resolve(); return; }
                existing.addEventListener('load', resolve, { once: true });
                existing.addEventListener('error', function () { reject(new Error('Could not load script: ' + src)); }, { once: true });
                return;
            }
            var script = document.createElement('script');
            script.src = src;
            script.async = true;
            script.onload = function () { script.dataset.loaded = 'true'; resolve(); };
            script.onerror = function () { reject(new Error('Could not load script: ' + src)); };
            document.head.appendChild(script);
        });
    }

    if (!window.msal) {
        await loadScriptOnce('https://cdn.jsdelivr.net/npm/@azure/msal-browser@4.25.0/lib/msal-browser.min.js');
    }
    if (!window.msal) throw new Error('MSAL Browser library did not load. Check the MSAL CDN request.');

    if (!window.msalReady && !window.msalInstance) {
        await loadScriptOnce('/js/msal-config.js?v=20261019-peei-mail');
    }
    if (window.msalReady) await window.msalReady;

    var msal = window.msalInstance;
    if (!msal || typeof msal.getAllAccounts !== 'function') {
        throw new Error('MSAL is not initialized. Check /js/msal-config.js and Azure Entra configuration.');
    }

    var account = msal.getActiveAccount() || msal.getAllAccounts()[0] || null;
    if (!account && interactive) {
        var loginResult = await msal.loginPopup({ scopes: ['User.Read', 'Mail.Send'] });
        account = loginResult && loginResult.account;
        if (account) msal.setActiveAccount(account);
    }
    if (!account) {
        throw new Error('Microsoft 365 is not connected in this browser. Click Connect Microsoft 365 first.');
    }

    try {
        var tokenResult = await msal.acquireTokenSilent({ account: account, scopes: ['User.Read', 'Mail.Send'] });
        if (tokenResult && tokenResult.accessToken) return tokenResult.accessToken;
    } catch (silentError) {
        if (!interactive) throw silentError;
    }

    if (interactive) {
        var popupToken = await msal.acquireTokenPopup({ account: account, scopes: ['User.Read', 'Mail.Send'] });
        if (popupToken && popupToken.accessToken) return popupToken.accessToken;
    }
    throw new Error('Unable to obtain Microsoft Graph access token. Please connect Microsoft 365 again.');
}

function ensureConnectMicrosoft365Button() {
    var popup = byId('mailPopup');
    var button = byId('connectMicrosoft365Button');

    // If the button is already in the page action bar, use it.
    // Otherwise create it inside the mail popup.
    if (!button && popup) {
        var sendControl = popup.querySelector('[data-click*="sendMail("]') ||
            popup.querySelector('[onclick*="sendMail("]') ||
            popup.querySelector('#sendMailBtn, #btnSendMail');

        button = document.createElement('button');
        button.type = 'button';
        button.id = 'connectMicrosoft365Button';
        button.className = 'export-button mail';
        button.textContent = 'Connect Microsoft 365';
        button.style.cssText = 'height:40px;padding:0 16px;border:1px solid #c19bea;border-radius:5px;background:#fff;color:#7224d2;font-weight:600;cursor:pointer;margin-right:8px;';

        if (sendControl && sendControl.parentNode) {
            sendControl.parentNode.insertBefore(button, sendControl);
        } else if (popup) {
            popup.appendChild(button);
        }
    }

    if (!button || button.dataset.microsoft365Bound === 'true') return;
    button.dataset.microsoft365Bound = 'true';

    button.addEventListener('click', async function () {
        var oldText = button.textContent;
        button.disabled = true;
        button.textContent = 'Connecting...';
        var errorLabel = byId('lblMailError');
        if (errorLabel) errorLabel.textContent = '';

        try {
            await getMicrosoft365MailToken(true);
            button.textContent = 'Microsoft 365 Connected';

            if (window.Swal) {
                await Swal.fire({
                    icon: 'success',
                    title: 'Microsoft 365 Connected',
                    text: 'You can now send the email directly from your Microsoft 365 mailbox.',
                    confirmButtonColor: '#0638bd'
                });
            } else {
                alert('Microsoft 365 connected successfully.');
            }
        } catch (err) {
            button.textContent = oldText;
            if (errorLabel) {
                errorLabel.textContent = 'Microsoft 365 connection failed: ' +
                    (err.message || 'Unknown error');
            } else {
                alert('Microsoft 365 connection failed: ' + (err.message || 'Unknown error'));
            }
        } finally {
            button.disabled = false;
        }
    });
}

async function sendMail() {
    var to = byId('txtMailTo').value.trim().replace(/[;,]\s*$/, '');
    var cc = byId('txtMailCC').value.trim().replace(/[;,]\s*$/, '');
    var subject = byId('txtMailSubject').value.trim();
    var body = byId('txtMailBody').value;
    byId('lblMailError').textContent = '';

    if (!to || !validAddresses(to)) {
        byId('lblMailError').textContent = 'Please enter valid To email addresses.';
        return;
    }
    if (cc && !validAddresses(cc)) {
        byId('lblMailError').textContent = 'Please enter valid CC email addresses.';
        return;
    }
    if (!subject) {
        byId('lblMailError').textContent = 'Email subject is required.';
        return;
    }
    if (!MAIL.excel && !MAIL.pdf && PEEI_UPLOADED_DOCUMENTS.length === 0) {
        byId('lblMailError').textContent = 'Please select Excel, PDF, or at least one uploaded document.';
        return;
    }
    if (!SLIP.quoteId || !SLIP.quotationId) {
        byId('lblMailError').textContent = 'Quote ID and Quotation ID are required. Reload the saved quotation.';
        return;
    }

    var btn = document.querySelector('#mailPopup [onclick*="sendMail("]') || byId('sendMailBtn') || byId('btnSendMail');
    var originalText = btn ? btn.textContent : '';
    if (btn) { btn.disabled = true; btn.textContent = 'Sending Email...'; }
    byId('mailLoadingOverlay').style.display = 'flex';

    try {
        // Silent token only: users can connect/sign in using the separate Connect Microsoft 365 button.
        var accessToken = await getMicrosoft365MailToken(false);
        function normalizeEmails(value) {
            return value.split(/[;,]/).map(function (email) { return email.trim(); }).filter(Boolean);
        }
        var toEmails = normalizeEmails(to);
        var ccEmails = normalizeEmails(cc);
        var toSet = new Set(toEmails.map(function (email) { return email.toLowerCase(); }));
        var duplicateCc = ccEmails.filter(function (email) { return toSet.has(email.toLowerCase()); });
        if (duplicateCc.length) {
            throw new Error('These email addresses are already present in To. Please remove them from CC: ' + duplicateCc.join(', '));
        }

        async function getSlipFile(type) {
            var response = await PEEI.raw('POST', '/slip/' + type, { quoteId: SLIP.quoteId, quotationId: SLIP.quotationId });
            if (!response.ok) {
                var errorMessage = '';
                try { var result = await response.json(); errorMessage = result.message || ''; } catch (_) { }
                throw new Error(errorMessage || type.toUpperCase() + ' generation failed (' + response.status + ').');
            }
            var blob = await response.blob();
            if (!blob.size) throw new Error(type.toUpperCase() + ' file is empty.');
            var quoteNumber = (SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId;
            var isExcel = type === 'excel';
            return {
                name: 'PEEI_GenerateSlip_' + quoteNumber + (isExcel ? '.xlsx' : '.pdf'),
                contentType: isExcel ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' : 'application/pdf',
                blob: blob
            };
        }
        function blobToBase64(blob) {
            return new Promise(function (resolve, reject) {
                var reader = new FileReader();
                reader.onload = function () { var result = reader.result; resolve(result.substring(result.indexOf(',') + 1)); };
                reader.onerror = function () { reject(new Error('Unable to read attachment.')); };
                reader.readAsDataURL(blob);
            });
        }

        var files = [];
        if (MAIL.excel) files.push(await getSlipFile('excel'));
        if (MAIL.pdf) files.push(await getSlipFile('pdf'));
        PEEI_UPLOADED_DOCUMENTS.forEach(function (item) {
            files.push({
                name: item.file.name,
                contentType: item.file.type || 'application/octet-stream',
                blob: item.file
            });
        });
        var totalBytes = files.reduce(function (total, file) { return total + file.blob.size; }, 0);
        if (totalBytes > 2.5 * 1024 * 1024) {
            throw new Error('Combined Excel, PDF, and uploaded documents exceed 2.5 MB. Please send fewer/smaller attachments.');
        }

        // Split recipients into separate messages by selected group so one group cannot see another group's addresses.
        var remaining = new Map(toEmails.map(function (email) { return [email.toLowerCase(), email]; }));
        var recipientBatches = [];
        MAIL_SELECTED_GROUPS.forEach(function (group) {
            var members = group.addresses.filter(function (email) {
                var key = email.toLowerCase();
                if (!remaining.has(key)) return false;
                remaining.delete(key);
                return true;
            });
            if (members.length) recipientBatches.push({ name: group.name, emails: members });
        });
        // Addresses typed manually or selected individually are sent separately for privacy.
        remaining.forEach(function (email) {
            recipientBatches.push({ name: email, emails: [email] });
        });
        if (!recipientBatches.length) throw new Error('No valid recipients remain after grouping.');

        var attachmentPayload = [];
        for (var i = 0; i < files.length; i++) {
            attachmentPayload.push({
                '@odata.type': '#microsoft.graph.fileAttachment',
                name: files[i].name,
                contentType: files[i].contentType,
                contentBytes: await blobToBase64(files[i].blob)
            });
        }

        var sentGroups = [];
        for (var batch of recipientBatches) {
            var message = {
                message: {
                    subject: subject,
                    body: { contentType: 'Text', content: body },
                    toRecipients: batch.emails.map(function (email) { return { emailAddress: { address: email } }; }),
                    ccRecipients: ccEmails.map(function (email) { return { emailAddress: { address: email } }; }),
                    attachments: attachmentPayload
                },
                saveToSentItems: true
            };
            var response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                method: 'POST',
                headers: { Authorization: 'Bearer ' + accessToken, 'Content-Type': 'application/json' },
                body: JSON.stringify(message)
            });
            if (!response.ok) {
                var graphError = await response.text();
                throw new Error('Microsoft Graph send failed for ' + batch.name + ' (' + response.status + '): ' + graphError.substring(0, 500));
            }
            sentGroups.push(batch.name);
        }

        // CC recipients also need visibility of every selected To address. Send a
        // separate summary to CC only, so no To recipient receives a duplicate and
        // no To group can see another group's recipient list in the To header.
        if (ccEmails.length) {
            var summaryBody = (body ? body.replace(/\s+$/, '') + '\n\n' : '') +
                'To recipients for this quotation:\n' + toEmails.join('\n');
            var summaryMessage = {
                message: {
                    subject: subject + ' — To Recipients Summary',
                    body: { contentType: 'Text', content: summaryBody },
                    toRecipients: ccEmails.map(function (email) { return { emailAddress: { address: email } }; }),
                    ccRecipients: [],
                    attachments: attachmentPayload
                },
                saveToSentItems: true
            };
            var summaryResponse = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                method: 'POST',
                headers: { Authorization: 'Bearer ' + accessToken, 'Content-Type': 'application/json' },
                body: JSON.stringify(summaryMessage)
            });
            if (!summaryResponse.ok) {
                var summaryError = await summaryResponse.text();
                throw new Error('Group emails were sent, but the CC To-recipients summary failed (' +
                    summaryResponse.status + '): ' + summaryError.substring(0, 500));
            }
        }

        closeMailPopup();
        var successMessage = 'PEEI quotation email sent separately to: ' + sentGroups.join(', ') +
            (ccEmails.length ? '. CC recipients also received a separate To-recipients summary.' : '');
        if (window.Swal) {
            await Swal.fire({ icon: 'success', title: 'Mail Sent!', text: successMessage, confirmButtonColor: '#0638bd' });
        } else {
            alert(successMessage);
        }
    } catch (e) {
        console.error('PEEI direct email error:', e);
        byId('lblMailError').textContent = 'Unable to send email: ' + (e.message || 'Unknown error');
    } finally {
        byId('mailLoadingOverlay').style.display = 'none';
        if (btn) { btn.disabled = false; btn.textContent = originalText || 'Send Mail'; }
    }
}

async function sendMailold() {
    var to = byId('txtMailTo').value.trim().replace(/[;,]\s*$/, '');
    var cc = byId('txtMailCC').value.trim().replace(/[;,]\s*$/, '');
    var subject = byId('txtMailSubject').value.trim();
    var body = byId('txtMailBody').value;

    byId('lblMailError').textContent = '';

    // Validate To
    if (!to || !validAddresses(to)) {
        byId('lblMailError').textContent =
            'Please enter valid recipient email addresses.';
        return;
    }

    // CC is mandatory
    if (!cc || !validAddresses(cc)) {
        byId('lblMailError').textContent =
            'Please enter valid CC email addresses.';
        return;
    }

    // Validate subject
    if (!subject) {
        byId('lblMailError').textContent =
            'Email subject is required.';
        return;
    }

    // Open a window synchronously to avoid popup blocking
    var outlookWindow = window.open('about:blank', '_blank');

    if (!outlookWindow) {
        byId('lblMailError').textContent =
            'Please allow pop-ups for this site and try again.';
        return;
    }

    byId('mailLoadingOverlay').style.display = 'flex';

    try {
        // 1. Check MSAL library
        if (!window.msal) {
            throw new Error(
                'MSAL library is not loaded. Check the MSAL CDN script.'
            );
        }

        // 2. Check MSAL configuration
        if (!window.msalReady) {
            throw new Error(
                'MSAL configuration did not load. Check the msal-config.js path.'
            );
        }

        // 3. Wait until MSAL initialization completes
        var msal = await window.msalReady;

        if (!window.msalInstance) {
            throw new Error(
                'MSAL initialization failed. Check the browser console.'
            );
        }

        // 4. Get the signed-in account
        var account = msal.getActiveAccount();

        if (!account) {
            var accounts = msal.getAllAccounts();
            account = accounts.length ? accounts[0] : null;
        }

        // 5. Sign in if no account exists
        if (!account) {
            var loginResult = await msal.loginPopup({
                scopes: ['User.Read', 'Mail.ReadWrite']
            });

            account = loginResult.account;

            if (account) {
                msal.setActiveAccount(account);
            }
        }

        if (!account) {
            throw new Error(
                'Microsoft 365 sign-in was not completed.'
            );
        }

        // 6. Acquire Graph access token
        var tokenResult;

        try {
            tokenResult = await msal.acquireTokenSilent({
                account: account,
                scopes: ['User.Read', 'Mail.ReadWrite']
            });
        } catch (silentError) {
            tokenResult = await msal.acquireTokenPopup({
                account: account,
                scopes: ['User.Read', 'Mail.ReadWrite']
            });
        }

        if (!tokenResult || !tokenResult.accessToken) {
            throw new Error(
                'Unable to obtain Microsoft Graph access token.'
            );
        }

        // 7. Download selected Excel/PDF files
        if (MAIL.excel) {
            await downloadSlipForOutlook('excel');
        }

        if (MAIL.pdf) {
            await downloadSlipForOutlook('pdf');
        }

        // 8. Normalize recipient addresses
        function normalizeEmails(value) {
            return value.split(/[;,]/)
                .map(function (email) {
                    return email.trim();
                })
                .filter(Boolean);
        }

        var toEmails = normalizeEmails(to);
        var ccEmails = normalizeEmails(cc);

        // Avoid duplicate CC recipients already present in To
        var toSet = new Set(
            toEmails.map(function (email) {
                return email.toLowerCase();
            })
        );

        ccEmails = ccEmails.filter(function (email) {
            return !toSet.has(email.toLowerCase());
        });

        if (ccEmails.length === 0) {
            throw new Error(
                'Enter at least one CC address different from the To recipients.'
            );
        }

        // 9. Prepare Outlook draft
        var message = {
            subject: subject,
            body: {
                contentType: 'Text',
                content: body
            },
            toRecipients: toEmails.map(function (email) {
                return {
                    emailAddress: {
                        address: email
                    }
                };
            }),
            ccRecipients: ccEmails.map(function (email) {
                return {
                    emailAddress: {
                        address: email
                    }
                };
            })
        };

        // 10. Create draft using Microsoft Graph
        var response = await fetch(
            'https://graph.microsoft.com/v1.0/me/messages',
            {
                method: 'POST',
                headers: {
                    'Authorization': 'Bearer ' + tokenResult.accessToken,
                    'Content-Type': 'application/json'
                },
                body: JSON.stringify(message)
            }
        );

        if (!response.ok) {
            var errorText = await response.text();

            throw new Error(
                'Draft creation failed (' +
                response.status + '): ' + errorText
            );
        }

        var draft = await response.json();

        // 11. Open the created draft
        closeMailPopup();

        outlookWindow.location.href =
            draft.webLink || 'https://outlook.office.com/mail/';

        var successMessage =
            'Outlook draft created with To and CC. ' +
            'Attach the downloaded files, review the email, and click Send.';

        if (window.Swal) {
            Swal.fire({
                icon: 'success',
                title: 'Outlook Draft Created',
                text: successMessage,
                confirmButtonColor: '#0638bd'
            });
        } else {
            alert(successMessage);
        }

    } catch (e) {
        console.error('Outlook Graph draft error:', e);

        if (outlookWindow && !outlookWindow.closed) {
            outlookWindow.close();
        }

        byId('lblMailError').textContent =
            'Unable to create Outlook draft: ' +
            (e.message || 'Unknown error');

    } finally {
        byId('mailLoadingOverlay').style.display = 'none';
    }
}


async function sendMailolddeplink() {
    var to = byId('txtMailTo').value.trim().replace(/[;,]\s*$/, '');
    var cc = byId('txtMailCC').value.trim().replace(/[;,]\s*$/, '');
    var subject = byId('txtMailSubject').value.trim();
    var body = byId('txtMailBody').value;

    byId('lblMailError').textContent = '';

    if (!to) {
        byId('lblMailError').textContent = 'Recipient email is required.';
        return;
    }

    if (!validAddresses(to)) {
        byId('lblMailError').textContent = 'Please enter valid recipient email addresses.';
        return;
    }

    if (cc && !validAddresses(cc)) {
        byId('lblMailError').textContent = 'Please enter valid CC email addresses.';
        return;
    }

    if (!subject) {
        byId('lblMailError').textContent = 'Email subject is required.';
        return;
    }

    // Open synchronously from the button click to avoid popup blocking.
    var outlookWindow = window.open('about:blank', '_blank');

    if (!outlookWindow) {
        byId('lblMailError').textContent =
            'Please allow pop-ups for this site and try again.';
        return;
    }

    byId('mailLoadingOverlay').style.display = 'flex';

    try {
        // Download only the selected attachments.
        if (MAIL.excel) {
            await downloadSlipForOutlook('excel');
        }

        if (MAIL.pdf) {
            await downloadSlipForOutlook('pdf');
        }

        var params = [
            'to=' + encodeURIComponent(to.replace(/[;,]\s*/g, ',')),
            'subject=' + encodeURIComponent(subject),
            'body=' + encodeURIComponent(
                body.replace(/\r\n/g, '\n')
                    .replace(/\r/g, '\n')
                    .replace(/\n/g, '\r\n')
            )
        ];

        console.log('CC value:', byId('txtMailCC').value);
        if (cc) {
            params.push(
                'cc=' + encodeURIComponent(cc.replace(/[;,]\s*/g, ','))
            );
        }

        var outlookUrl =
            'https://outlook.office.com/mail/deeplink/compose?' +
            params.join('&');

        outlookWindow.location.href = outlookUrl;

        closeMailPopup();

        var msg =
            'Outlook draft opened. Attach the downloaded files, review the email, and click Send.';

        if (window.Swal) {
            Swal.fire({
                icon: 'info',
                title: 'Outlook Draft Ready',
                text: msg,
                confirmButtonColor: '#0638bd'
            });
        } else {
            alert(msg);
        }
    } catch (e) {
        if (!outlookWindow.closed) {
            outlookWindow.close();
        }

        byId('lblMailError').textContent =
            'Unable to prepare Outlook draft: ' + e.message;
    } finally {
        byId('mailLoadingOverlay').style.display = 'none';
    }
}

async function downloadSlipForOutlook(type) {
    var response = await PEEI.raw('POST', '/slip/' + type, {
        quoteId: SLIP.quoteId,
        quotationId: SLIP.quotationId
    });

    if (!response.ok) {
        var result = null;

        try {
            result = await response.json();
        } catch (_) { }

        throw new Error(
            (result && result.message) ||
            type.toUpperCase() + ' download failed (' + response.status + ').'
        );
    }

    var extension = {
        excel: 'xlsx',
        pdf: 'pdf'
    }[type];

    var quoteNumber =
        (SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId;

    var fileName =
        'PEEI_GenerateSlip_' + quoteNumber + '.' + extension;

    var blob = await response.blob();

    if (!blob.size) {
        throw new Error(type.toUpperCase() + ' file is empty.');
    }

    var objectUrl = URL.createObjectURL(blob);
    var link = document.createElement('a');

    link.href = objectUrl;
    link.download = fileName;

    document.body.appendChild(link);
    link.click();
    link.remove();

    setTimeout(function () {
        URL.revokeObjectURL(objectUrl);
    }, 10000);
}


// ── Mail popup: group / recipient search (To + CC) ──
// Same behaviour as the CGL slip popup. Type 2+ characters of a group name or email;
// pick "Group: X" to add every email of that group, or pick a single person.
// Calls GET /api/peei/email-recipients (stored procedure SP_SEARCH_EMAILMASTER).
var MAIL_SEARCH = { states: {}, cache: {}, cacheKeys: [], ready: false };
var MAIL_SELECTED_GROUPS = [];

function initMailRecipientSearch() {
    if (MAIL_SEARCH.ready) { return; }
    MAIL_SEARCH.ready = true;

    if (!byId('mailSuggestStyle')) {
        var st = document.createElement('style');
        st.id = 'mailSuggestStyle';
        st.textContent =
            '#mailPopup .mail-field{position:relative}' +
            '.mail-suggestions{position:absolute;left:0;right:0;top:100%;z-index:100001;max-height:220px;overflow-y:auto;' +
            'background:#fff;border:1px solid #c5cfdd;border-radius:6px;box-shadow:0 6px 18px rgba(0,0,0,.18);margin-top:2px}' +
            '.mail-suggestion{display:block;width:100%;text-align:left;border:0;border-bottom:1px solid #eef1f6;background:#fff;' +
            'padding:8px 12px;cursor:pointer;font:inherit;font-size:13px;color:#111}' +
            '.mail-suggestion:last-child{border-bottom:0}' +
            '.mail-suggestion:hover,.mail-suggestion:focus{background:#eef4ff;outline:none}' +
            '.mail-suggestion strong{display:block;font-weight:600}' +
            '.mail-suggestion small{display:block;color:#667085;font-size:12px}' +
            'div.mail-suggestion{cursor:default;color:#667085}div.mail-suggestion:hover{background:#fff}';
        document.head.appendChild(st);
    }

    ['txtMailTo', 'txtMailCC'].forEach(function (id) {
        var input = byId(id);
        var list = document.createElement('div');
        list.id = id + 'Suggestions';
        list.className = 'mail-suggestions';
        list.setAttribute('role', 'listbox');
        list.style.display = 'none';
        input.parentNode.appendChild(list);
        input.setAttribute('autocomplete', 'off');
        input.setAttribute('aria-autocomplete', 'list');
        input.setAttribute('aria-expanded', 'false');
        input.addEventListener('input', searchMailRecipients);
    });

    document.addEventListener('click', function (e) {
        if (!e.target.closest || e.target.closest('.mail-field')) { return; }
        hideMailSuggestions('txtMailTo');
        hideMailSuggestions('txtMailCC');
    });
}

function resetMailRecipientSearch() {
    Object.keys(MAIL_SEARCH.states).forEach(function (id) {
        var s = MAIL_SEARCH.states[id];
        window.clearTimeout(s.timer);
        if (s.controller) { s.controller.abort(); }
    });
    MAIL_SEARCH.states = {};
    hideMailSuggestions('txtMailTo');
    hideMailSuggestions('txtMailCC');
}

function hideMailSuggestions(inputId) {
    var list = byId(inputId + 'Suggestions');
    var input = byId(inputId);
    if (list) { list.style.display = 'none'; list.innerHTML = ''; }
    if (input) { input.setAttribute('aria-expanded', 'false'); }
}

function lastMailTerm(input) {
    return input.value.split(/[;,]/).pop().trim();
}



// async function searchMailRecipients(event) {
//     var input = event.currentTarget;
//     var inputId = input.id;

//     var state = MAIL_SEARCH.states[inputId] ||
//         (MAIL_SEARCH.states[inputId] = {});

//     // Cancel the previous debounce and request.
//     window.clearTimeout(state.timer);

//     if (state.controller) {
//         state.controller.abort();
//         state.controller = null;
//     }

//     var term = lastMailTerm(input);

//     hideMailSuggestions(inputId);

//     if (term.length < 2) {
//         return;
//     }

//     var key = term.toLowerCase();

//     // Reuse cached results for the same search term.
//     if (MAIL_SEARCH.cache[key]) {
//         renderMailSuggestions(
//             input,
//             MAIL_SEARCH.cache[key],
//             term
//         );
//         return;
//     }

//     state.timer = window.setTimeout(async function () {
//         var controller = new AbortController();
//         state.controller = controller;

//         try {
//             console.log(
//                 '[EmailSearch] Searching:',
//                 term,
//                 'Input:',
//                 inputId
//             );

//             // Prepare the existing PEEI/JWT headers.
//             var requestHeaders;

//             try {
//                 if (
//                     typeof PEEI === 'undefined' ||
//                     typeof PEEI.headers !== 'function'
//                 ) {
//                     throw new Error(
//                         'PEEI.headers() is not available.'
//                     );
//                 }

//                 requestHeaders = PEEI.headers();

//                 console.log(
//                     '[EmailSearch] Headers prepared.'
//                 );
//             } catch (headerError) {
//                 console.error(
//                     '[EmailSearch] Header preparation failed:',
//                     headerError
//                 );

//                 renderMailSuggestionMessage(
//                     input,
//                     'Unable to prepare login headers. Check Console.'
//                 );
//                 return;
//             }

//             var apiUrl =
//                 '/api/peei/email-recipients?searchTerm=' +
//                 encodeURIComponent(term);

//             console.log(
//                 '[EmailSearch] Calling API:',
//                 apiUrl
//             );

//             var response = await fetch(apiUrl, {
//                 method: 'GET',
//                 headers: requestHeaders,
//                 signal: controller.signal
//             });

//             console.log(
//                 '[EmailSearch] HTTP status:',
//                 response.status
//             );

//             if (!response.ok) {
//                 var errorText = await response.text();

//                 console.error(
//                     '[EmailSearch] API failed:',
//                     response.status,
//                     errorText
//                 );

//                 renderMailSuggestionMessage(
//                     input,
//                     response.status === 401 ||
//                         response.status === 403
//                         ? 'Session expired or access denied. Please log in again.'
//                         : 'Email search failed (HTTP ' +
//                         response.status + ').'
//                 );

//                 return;
//             }

//             var result = await response.json();

//             console.log(
//                 '[EmailSearch] API response:',
//                 result
//             );

//             // Support direct arrays and common wrapped responses.
//             var recipients = Array.isArray(result)
//                 ? result
//                 : result && Array.isArray(result.recipients)
//                     ? result.recipients
//                     : result && Array.isArray(result.data)
//                         ? result.data
//                         : result && Array.isArray(result.items)
//                             ? result.items
//                             : null;

//             if (recipients === null) {
//                 console.error(
//                     '[EmailSearch] Unexpected response format:',
//                     result
//                 );

//                 renderMailSuggestionMessage(
//                     input,
//                     'Unexpected email search response format.'
//                 );
//                 return;
//             }

//             // Ignore stale responses if the user kept typing.
//             if (
//                 lastMailTerm(input).toLowerCase() !== key
//             ) {
//                 return;
//             }

//             if (!recipients.length) {
//                 renderMailSuggestionMessage(
//                     input,
//                     'No matching email recipients found.'
//                 );
//                 return;
//             }

//             // Cache the successful response.
//             MAIL_SEARCH.cache[key] = recipients;

//             if (!MAIL_SEARCH.cacheKeys.includes(key)) {
//                 MAIL_SEARCH.cacheKeys.push(key);
//             }

//             while (MAIL_SEARCH.cacheKeys.length > 50) {
//                 var oldKey = MAIL_SEARCH.cacheKeys.shift();
//                 delete MAIL_SEARCH.cache[oldKey];
//             }

//             console.log(
//                 '[EmailSearch] Recipients found:',
//                 recipients.length
//             );

//             renderMailSuggestions(
//                 input,
//                 recipients,
//                 term
//             );

//         } catch (error) {
//             if (error && error.name === 'AbortError') {
//                 return;
//             }

//             console.error(
//                 '[EmailSearch] Request error:',
//                 error
//             );

//             renderMailSuggestionMessage(
//                 input,
//                 'Unable to search email recipients. Check Console.'
//             );

//         } finally {
//             if (state.controller === controller) {
//                 state.controller = null;
//             }
//         }
//     }, 350);
// }


function searchMailRecipients(event) {
    var input = event.currentTarget;
    var state = MAIL_SEARCH.states[input.id] || (MAIL_SEARCH.states[input.id] = {});
    window.clearTimeout(state.timer);
    if (state.controller) { state.controller.abort(); }
    state.controller = null;

    var term = lastMailTerm(input);
    hideMailSuggestions(input.id);
    if (term.length < 2) { return; }

    var key = term.toLowerCase();
    if (MAIL_SEARCH.cache[key]) { renderMailSuggestions(input, MAIL_SEARCH.cache[key], term); return; }

    state.timer = window.setTimeout(async function () {
        state.controller = new AbortController();
        try {
            // var res = await fetch('/api/peei/email-recipients?searchTerm=' + encodeURIComponent(term), {
            //     signal: state.controller.signal
            // });

            var res = await fetch(
                '/api/peei/email-recipients?searchTerm=' + encodeURIComponent(term),
                {
                    method: 'GET',
                    headers: PEEI.headers(),
                    signal: state.controller.signal
                }
            );

            if (!res.ok) {
                var j = null; try { j = await res.json(); } catch (x) { }
                throw new Error((j && j.message) || ('Search failed (' + res.status + ')'));
            }
            var recipients = await res.json();
            if (lastMailTerm(input).toLowerCase() !== key) { return; }   // user kept typing
            MAIL_SEARCH.cache[key] = recipients;
            MAIL_SEARCH.cacheKeys.push(key);
            if (MAIL_SEARCH.cacheKeys.length > 50) { delete MAIL_SEARCH.cache[MAIL_SEARCH.cacheKeys.shift()]; }
            renderMailSuggestions(input, recipients, term);
        } catch (err) {
            if (err && err.name === 'AbortError') { return; }
            renderMailSuggestionMessage(input, 'Unable to search email recipients.');
        }
    }, 450);
}

function renderMailSuggestions(input, recipients, term) {
    var list = byId(input.id + 'Suggestions');
    list.innerHTML = '';
    var termLower = term.toLowerCase();

    var normalized = (recipients || []).map(function (r) {
        return {
            emailAddress: r.emailAddress || r.EmailAddress || '',
            groupName: r.groupName || r.GroupName || '',
            displayName: r.displayName || r.DisplayName || ''
        };
    }).filter(function (r) { return r.emailAddress; });

    // Group suggestions: group name contains the typed text -> add all its emails
    var groups = {}, groupOrder = [];
    normalized.forEach(function (r) {
        var g = r.groupName.trim().toLowerCase();
        if (!g || g.indexOf(termLower) < 0) { return; }
        if (!groups[g]) { groups[g] = { name: r.groupName.trim(), addresses: {}, order: [] }; groupOrder.push(g); }
        var a = r.emailAddress.toLowerCase();
        if (!groups[g].addresses[a]) { groups[g].addresses[a] = r.emailAddress; groups[g].order.push(a); }
    });
    groupOrder.forEach(function (g) {
        var grp = groups[g];
        var emails = grp.order.map(function (a) { return grp.addresses[a]; });
        addMailSuggestion(list, 'Group: ' + grp.name, emails.length + ' email recipient(s) — select to add all',
            function () { addSelectedMailGroup(input, grp.name, emails); });
    });

    // Individual suggestions (unique by email)
    var seen = {};
    normalized.forEach(function (r) {
        var a = r.emailAddress.toLowerCase();
        if (seen[a]) { return; }
        seen[a] = true;
        var label = r.displayName ? r.displayName + ' <' + r.emailAddress + '>' : r.emailAddress;
        addMailSuggestion(list, label, r.groupName,
            function () { addSelectedMailRecipients(input, [r.emailAddress]); });
    });

    if (!list.childElementCount) { renderMailSuggestionMessage(input, 'No matching email recipients found.'); }
    else { list.style.display = 'block'; input.setAttribute('aria-expanded', 'true'); }
}

function addMailSuggestion(list, label, detail, onSelect) {
    var btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'mail-suggestion';
    btn.setAttribute('role', 'option');
    var title = document.createElement('strong');
    title.textContent = label;
    btn.appendChild(title);
    if (detail) {
        var small = document.createElement('small');
        small.textContent = detail;
        btn.appendChild(small);
    }
    btn.addEventListener('click', onSelect);
    list.appendChild(btn);
}

function renderMailSuggestionMessage(input, message) {
    var list = byId(input.id + 'Suggestions');
    list.innerHTML = '';
    var d = document.createElement('div');
    d.className = 'mail-suggestion';
    d.textContent = message;
    list.appendChild(d);
    list.style.display = 'block';
    input.setAttribute('aria-expanded', 'true');
}

function addSelectedMailGroup(input, groupName, addresses) {
    var clean = (addresses || []).map(function (a) { return String(a || '').trim(); }).filter(Boolean);
    // Only To group selections define the privacy batches. A group selected in CC
    // remains a normal CC list and must not affect To recipient batching.
    if (input && input.id === 'txtMailTo') {
        var key = String(groupName || '').trim().toLowerCase();
        if (key && clean.length) {
            var existing = MAIL_SELECTED_GROUPS.find(function (g) { return g.key === key; });
            if (existing) {
                var seen = new Set(existing.addresses.map(function (a) { return a.toLowerCase(); }));
                clean.forEach(function (a) {
                    if (!seen.has(a.toLowerCase())) {
                        existing.addresses.push(a);
                        seen.add(a.toLowerCase());
                    }
                });
            } else {
                MAIL_SELECTED_GROUPS.push({ key: key, name: groupName, addresses: clean.slice() });
            }
        }
    }
    addSelectedMailRecipients(input, clean);
}

function addSelectedMailRecipients(input, addresses) {
    var value = input.value;
    var sep = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
    var preceding = sep < 0 ? [] : value.slice(0, sep).split(/[;,]/).map(function (a) { return a.trim(); }).filter(Boolean);
    var map = {}, order = [];
    preceding.concat(addresses).forEach(function (a) {
        var n = (a || '').trim();
        if (!n) { return; }
        var k = n.toLowerCase();
        if (!map[k]) { map[k] = n; order.push(k); }
    });
    input.value = order.length ? order.map(function (k) { return map[k]; }).join('; ') + '; ' : '';
    hideMailSuggestions(input.id);
    input.focus();
}

document.addEventListener('click', function (e) { if (e.target && e.target.id === 'mailOverlay') closeMailPopup(); });
document.addEventListener('keydown', function (e) {
    if (e.key === 'Escape' && byId('mailPopup').style.display === 'block') {
        var open = ['txtMailTo', 'txtMailCC'].filter(function (id) { var l = byId(id + 'Suggestions'); return l && l.style.display === 'block'; });
        if (open.length) { open.forEach(hideMailSuggestions); } else { closeMailPopup(); }
    }
});


// =====================================================================
//  Send to Insurance Company  (same flow as the IAR slip page)
//  1. pick insurance company + recipients   (GET /api/insurance-company-rfq/companies, .../{id}/recipients)
//  2. mail the Excel + PDF slip from the user's Microsoft 365 mailbox (Microsoft Graph)
//  3. record the RFQ assignment so it shows in the insurer portal    (POST /api/insurance-company-rfq/assign, productCode PEEI)
// =====================================================================
(function () {
    if (window.__peeiInsurerPopupReady) { return; }       // the page includes this script twice - bind only once
    window.__peeiInsurerPopupReady = true;

    function el(id) { return document.getElementById(id); }

    function storedToken() {
        var t = sessionStorage.getItem('authToken') || sessionStorage.getItem('token') ||
            localStorage.getItem('authToken') || localStorage.getItem('token') || '';
        return String(t).replace(/^Bearer\s+/i, '').trim();
    }
    function currentLoginId() {
        return Number(sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || 0);
    }

    // common API (not /api/peei): JWT + X-Login-Id, same as the IAR page
    async function rfqFetch(url, options) {
        var headers = new Headers((options && options.headers) || {});
        var token = storedToken();
        if (token) { headers.set('Authorization', 'Bearer ' + token); }
        if (currentLoginId() > 0) { headers.set('X-Login-Id', String(currentLoginId())); }
        var response = await fetch(url, Object.assign({}, options || {}, { headers: headers }));
        if (response.status === 401) { throw new Error('Login session expired. Please login again.'); }
        return response;
    }

    // camelCase / PascalCase tolerant property reader
    function pick(obj) {
        if (!obj || typeof obj !== 'object') { return ''; }
        for (var i = 1; i < arguments.length; i++) {
            var name = String(arguments[i]).toLowerCase();
            var key = Object.keys(obj).find(function (k) { return k.toLowerCase() === name; });
            if (key && obj[key] !== null && obj[key] !== undefined) { return obj[key]; }
        }
        return '';
    }
    function asList(result) {
        if (Array.isArray(result)) { return result; }
        if (!result) { return []; }
        return result.data || result.items || result.companies || result.recipients || [];
    }

    function init() {
        var openBtn = el('openInsuranceCompanyButton');
        var overlay = el('insuranceCompanyOverlay');
        var popup = el('insuranceCompanyPopup');
        if (!openBtn || !overlay || !popup) { return; }

        var select = el('insuranceCompanySelect');
        var box = el('insuranceCompanyRecipients');
        var status = el('insuranceCompanyMessage');
        var sendBtn = el('sendToInsuranceCompanyButton');
        var companiesLoaded = false;

        function setStatus(msg) { if (status) { status.textContent = msg || ''; } }

        function openPopup() {
            loadCompanies();
            overlay.hidden = false; overlay.style.display = 'block';
            popup.hidden = false; popup.style.display = 'flex';
            popup.setAttribute('aria-hidden', 'false');
        }
        function closePopup() {
            overlay.hidden = true; overlay.style.display = 'none';
            popup.setAttribute('aria-hidden', 'true');
        }

        async function loadCompanies() {
            if (companiesLoaded) { return; }
            select.innerHTML = '<option value="">Loading insurance companies...</option>';
            try {
                var response = await rfqFetch('/api/insurance-company-rfq/companies', { cache: 'no-store' });
                if (!response.ok) { throw new Error('Unable to load insurance companies.'); }
                var companies = asList(await response.json());
                select.innerHTML = '<option value="">Select Insurance Company</option>';
                companies.forEach(function (c) {
                    var id = pick(c, 'companyId'), name = pick(c, 'companyName');
                    if (id === '' || !name) { return; }
                    var o = document.createElement('option');
                    o.value = String(id); o.textContent = String(name);
                    select.appendChild(o);
                });
                if (select.options.length === 1) { select.options[0].textContent = 'No insurance companies found.'; }
                companiesLoaded = true;
            } catch (e) {
                console.error('PEEI insurance company loading error:', e);
                select.innerHTML = '<option value="">Unable to load insurance companies</option>';
                setStatus(e.message);
            }
        }

        async function loadRecipients() {
            var companyId = select.value;
            box.textContent = ''; setStatus('');
            if (!companyId) { box.textContent = 'Select an insurance company first.'; return; }
            box.textContent = 'Loading recipients...';
            try {
                var response = await rfqFetch('/api/insurance-company-rfq/companies/' + encodeURIComponent(companyId) + '/recipients', { cache: 'no-store' });
                if (!response.ok) { throw new Error('Unable to load recipients (' + response.status + ').'); }
                var recipients = asList(await response.json());
                box.replaceChildren();
                if (!recipients.length) { box.textContent = 'No active recipients found for this company.'; return; }
                recipients.forEach(function (r) {
                    var loginId = pick(r, 'loginId');
                    if (loginId === '' || loginId == null) { return; }
                    var email = pick(r, 'email', 'loginEmail');
                    var userName = pick(r, 'userName', 'loginName');

                    var label = document.createElement('label');
                    label.style.cssText = 'display:flex;gap:8px;align-items:center;margin:7px 0;';
                    var cb = document.createElement('input');
                    cb.type = 'checkbox'; cb.className = 'insurance-company-recipient';
                    cb.value = String(loginId);
                    cb.dataset.email = String(email || '');
                    cb.dataset.loginPassword = String(pick(r, 'loginPassword') || '');
                    cb.dataset.portalUrl = String(pick(r, 'portalUrl') || '');
                    cb.dataset.loginName = String(userName || '');
                    var text = document.createElement('span');
                    text.textContent = (userName || loginId) + ' (' + (email || 'No email') + ')';
                    label.append(cb, text);
                    box.appendChild(label);
                });
                if (!box.children.length) { box.textContent = 'No valid recipient records found.'; }
            } catch (e) {
                console.error('PEEI recipient loading error:', e);
                box.textContent = 'Unable to load recipients.';
                setStatus(e.message);
            }
        }

        function selectedRecipients() {
            return Array.from(box.querySelectorAll('.insurance-company-recipient:checked'));
        }

        function blobToBase64(blob) {
            return new Promise(function (resolve, reject) {
                var reader = new FileReader();
                reader.onload = function () { var s = reader.result; resolve(s.substring(s.indexOf(',') + 1)); };
                reader.onerror = function () { reject(new Error('Unable to read attachment.')); };
                reader.readAsDataURL(blob);
            });
        }

        async function slipFile(type) {
            var res = await PEEI.raw('POST', '/slip/' + type, { quoteId: SLIP.quoteId, quotationId: SLIP.quotationId });
            if (!res.ok) {
                var msg = ''; try { msg = (await res.json()).message || ''; } catch (_) { }
                throw new Error(msg || (type.toUpperCase() + ' generation failed (' + res.status + ').'));
            }
            var blob = await res.blob();
            if (!blob.size) { throw new Error(type.toUpperCase() + ' file is empty.'); }
            var number = (SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId;
            var isExcel = type === 'excel';
            return {
                name: 'PEEI_GenerateSlip_' + number + (isExcel ? '.xlsx' : '.pdf'),
                contentType: isExcel ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' : 'application/pdf',
                blob: blob
            };
        }

        async function sendRfq() {
            var companyId = Number(select.value || 0);
            var selected = selectedRecipients();
            var recipientLoginIds = selected.map(function (cb) { return Number(cb.value); });
            var emails = selected.map(function (cb) { return String(cb.dataset.email || '').trim(); });

            if (!companyId) { setStatus('Please select an insurance company.'); return; }
            if (!selected.length || emails.some(function (x) { return !x; })) { setStatus('Please select valid recipients with email addresses.'); return; }
            if (!SLIP.quoteId || !SLIP.quotationId) { setStatus('Quote ID or Quotation ID is missing.'); return; }
            if (!(currentLoginId() > 0)) { setStatus('Application session expired. Please login again.'); return; }

            sendBtn.disabled = true;
            sendBtn.firstElementChild.textContent = 'Sending...';
            try {
                var accessToken = await getMicrosoft365MailToken(true);     // signs in to Microsoft 365 when not connected yet

                var files = [await slipFile('excel'), await slipFile('pdf')];
                var total = files.reduce(function (s, f) { return s + f.blob.size; }, 0);
                if (total > 2.5 * 1024 * 1024) { throw new Error('Excel and PDF attachments exceed 2.5 MB.'); }
                var attachments = [];
                for (var i = 0; i < files.length; i++) {
                    attachments.push({
                        '@odata.type': '#microsoft.graph.fileAttachment',
                        name: files[i].name, contentType: files[i].contentType,
                        contentBytes: await blobToBase64(files[i].blob)
                    });
                }

                var quoteNumber = (SLIP.data && SLIP.data.quoteNumber) || String(SLIP.quoteId);
                var portalUrl = selected[0].dataset.portalUrl || '';
                var names = selected.map(function (cb) { return cb.dataset.loginName; }).filter(Boolean);
                var passwords = selected.map(function (cb) { return cb.dataset.loginPassword; }).filter(Boolean);
                var body =
                    'Dear Insurance Company,\n\n' +
                    'Please find attached the PEEI quotation slip for your review.\n\n' +
                    'Quote Number: ' + quoteNumber + '\n\n' +
                    'Insurance Company Portal: ' + (portalUrl || 'Please contact Arron Insurance Brokers for the portal link.') + '\n' +
                    'Login ID(s): ' + (names.length ? names.join(', ') : 'Please contact Arron Insurance Brokers.') + '\n' +
                    'Login Password(s): ' + (passwords.length ? passwords.join(', ') : 'Please contact Arron Insurance Brokers.') + '\n\n' +
                    'Please log in to the portal to review the RFQ.\n\n' +
                    'Regards,\nAdani Insurance ';

                var graph = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: { Authorization: 'Bearer ' + accessToken, 'Content-Type': 'application/json' },
                    body: JSON.stringify({
                        message: {
                            subject: 'PEEI RFQ - ' + quoteNumber,
                            body: { contentType: 'Text', content: body },
                            toRecipients: emails.map(function (address) { return { emailAddress: { address: address } }; }),
                            attachments: attachments
                        },
                        saveToSentItems: true
                    })
                });
                if (!graph.ok) {
                    var detail = await graph.text();
                    throw new Error('Microsoft Graph sendMail failed (' + graph.status + '): ' + detail.substring(0, 700));
                }

                var assign = await rfqFetch('/api/insurance-company-rfq/assign', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({
                        quoteId: SLIP.quoteId, quotationId: SLIP.quotationId,
                        companyId: companyId, productCode: 'PEEI', recipientLoginIds: recipientLoginIds
                    })
                });
                var assignResult = await assign.json().catch(function () { return {}; });
                if (!assign.ok) {
                    throw new Error('Email sent, but assignment saving failed: ' + (assignResult.message || assign.status));
                }

                var okText = 'PEEI RFQ email sent and assignment saved successfully.';
                setStatus(okText);
                if (window.Swal) {
                    await Swal.fire({ icon: 'success', title: 'RFQ Sent Successfully', text: okText, confirmButtonColor: '#2a6ab1' });
                } else { alert(okText); }
                closePopup();
            } catch (e) {
                console.error('PEEI Send RFQ error:', e);
                setStatus(e.message || 'Unable to send PEEI RFQ.');
                alert(e.message || 'Unable to send PEEI RFQ.');
            } finally {
                sendBtn.disabled = false;
                sendBtn.firstElementChild.textContent = 'Send RFQ';
            }
        }

        openBtn.addEventListener('click', openPopup);
        el('closeInsuranceCompanyPopup').addEventListener('click', closePopup);
        el('cancelInsuranceCompanyPopup').addEventListener('click', closePopup);
        overlay.addEventListener('click', function (ev) { if (ev.target === overlay) { closePopup(); } });
        document.addEventListener('keydown', function (ev) { if (ev.key === 'Escape' && !overlay.hidden) { closePopup(); } });
        select.addEventListener('change', loadRecipients);
        el('insuranceCompanySelectAll').addEventListener('click', function () {
            var boxes = box.querySelectorAll('.insurance-company-recipient');
            var all = boxes.length > 0 && Array.from(boxes).every(function (cb) { return cb.checked; });
            boxes.forEach(function (cb) { cb.checked = !all; });
        });
        sendBtn.addEventListener('click', sendRfq);
    }

    if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', init); } else { init(); }
})();