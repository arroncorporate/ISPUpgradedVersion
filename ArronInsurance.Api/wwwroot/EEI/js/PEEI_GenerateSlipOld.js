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

document.addEventListener('DOMContentLoaded', function() {
    // login check removed (PEEI.requireLogin is not available / was stopping the page)

    SLIP.quoteId = parseInt(PEEI.qs('quoteId'), 10) || 0;
    SLIP.quotationId = parseInt(PEEI.qs('quotationId'), 10) || 0;
    if (!SLIP.quoteId || !SLIP.quotationId) { showError('Quote id / quotation id is missing in the URL.'); return; }

    loadSlip().then(function() {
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
    byId('rptLocations').innerHTML = (s.annexure || []).map(function(r) {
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
    byId('rptClaimCards').innerHTML = cards.map(function(c) {
        return '<div class="claim-card"><div class="claim-card-title">' + e(c.companyName) + '</div>' +
            '<table class="claim-table"><thead><tr><th>Year</th><th>Premium<br />in Lakhs (&#x20B9;)</th>' +
            '<th>Claims<br />in Lakhs (&#x20B9;)</th><th>Claims<br />Ratio</th><th>Incident</th></tr></thead><tbody>' +
            c.rows.map(function(r) {
                return '<tr class="' + (r.isTotal ? 'claim-total' : '') + '"><td>' + e(r.year) + '</td><td>' + e(r.premium) +
                    '</td><td>' + e(r.incurred) + '</td><td>' + e(r.ratio) + '</td><td>' + e(r.remark) + '</td></tr>';
            }).join('') + '</tbody></table></div>';
    }).join('');

    // 4. Add-on covers
    var addons = s.addons || [];
    byId('pnlAddons').style.display = addons.length ? '' : 'none';
    byId('rptAddons').innerHTML = addons.map(function(a) {
        return '<tr><td>' + e(a.addonName) + '</td><td>' + e(a.addonValue) + '</td></tr>';
    }).join('');

    // 5. Clauses
    var clauses = s.clauses || [];
    byId('pnlClauses').style.display = clauses.length ? '' : 'none';
    byId('rptClauses').innerHTML = clauses.map(function(c) { return '<div class="clause-item">' + e(c) + '</div>'; }).join('');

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
    byId(listId).innerHTML = items.map(function(t) {
        return '<div class="special-condition-item">&#8226; ' + PEEI.esc(t) + '</div>';
    }).join('');
}

// ── Back / Print ──
function goBack() {
    location.href = PEEI_CFG.pages.master + '?Info=' + encodeURIComponent(PEEI.productId()) +
        '&quotationId=' + SLIP.quotationId + '&quoteid=' + SLIP.quoteId;
}

function printSlip(fromUrl) {
    document.querySelectorAll('.section').forEach(function(s) { s.classList.remove('collapsed'); });
    window.onafterprint = function() {
        try { history.replaceState(null, '', location.href.replace(/([?&])print=1(&|$)/, '$1').replace(/[?&]$/, '')); } catch (x) { }
    };
    setTimeout(function() { window.print(); }, 250);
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

function openMailPopup() {
    byId('lblMailError').textContent = '';
    // attachment names = the same files that are downloaded / sent, e.g. PEEI_GenerateSlip_2026RE61L0PEEI6868.xlsx
    var key = String((SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId).replace(/[^A-Za-z0-9_-]/g, '');
    [['Excel', 'xlsx'], ['Pdf', 'pdf']].forEach(function(t) {
        var sp = document.querySelector('#attachRow' + t[0] + ' span');
        if (sp) { sp.innerHTML = '&#x1F4CE;&nbsp; PEEI_GenerateSlip_' + key + '.' + t[1]; }
    });
    byId('mailOverlay').style.display = 'block';
    byId('mailPopup').style.display = 'block';
    document.body.classList.add('mail-popup-open');
    initMailRecipientSearch();
    setTimeout(function() { byId('txtMailTo').focus(); }, 50);
    return false;
}

function closeMailPopup() {
    resetMailRecipientSearch();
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


async function sendMail() {
    var to = byId('txtMailTo').value.trim().replace(/[;,]\s*$/, '');
    var cc = byId('txtMailCC').value.trim().replace(/[;,]\s*$/, '');
    var subject = byId('txtMailSubject').value.trim();
    var body = byId('txtMailBody').value;

    byId('lblMailError').textContent = '';

    if (!to || !validAddresses(to)) {
        byId('lblMailError').textContent =
            'Please enter valid To email addresses.';
        return;
    }

    if (!cc || !validAddresses(cc)) {
        byId('lblMailError').textContent =
            'Please enter valid CC email addresses.';
        return;
    }

    if (!subject) {
        byId('lblMailError').textContent =
            'Email subject is required.';
        return;
    }

    if (!MAIL.excel && !MAIL.pdf) {
        byId('lblMailError').textContent =
            'Please select at least one attachment.';
        return;
    }

    // Open a tab immediately to avoid popup blocking.
    var outlookWindow = window.open('about:blank', '_blank');

    if (!outlookWindow) {
        byId('lblMailError').textContent =
            'Please allow pop-ups for this website.';
        return;
    }

    byId('mailLoadingOverlay').style.display = 'flex';

    try {
        // 1. Validate MSAL.
        if (!window.msal || !window.msalReady) {
            throw new Error(
                'MSAL is not loaded. Check the MSAL script and configuration.'
            );
        }

        var msal = await window.msalReady;

        if (!window.msalInstance) {
            throw new Error('MSAL initialization failed.');
        }

        // 2. Get the signed-in Microsoft 365 account.
        var account = msal.getActiveAccount();

        if (!account) {
            var accounts = msal.getAllAccounts();
            account = accounts.length ? accounts[0] : null;
        }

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

        // 3. Acquire Graph access token.
        var tokenResult;

        try {
            tokenResult = await msal.acquireTokenSilent({
                account: account,
                scopes: ['User.Read', 'Mail.ReadWrite']
            });
        } catch (e) {
            tokenResult = await msal.acquireTokenPopup({
                account: account,
                scopes: ['User.Read', 'Mail.ReadWrite']
            });
        }

        var accessToken = tokenResult && tokenResult.accessToken;

        if (!accessToken) {
            throw new Error(
                'Unable to obtain Microsoft Graph access token.'
            );
        }

        var headers = {
            'Authorization': 'Bearer ' + accessToken,
            'Content-Type': 'application/json'
        };

        // 4. Normalize recipients.
        function normalizeEmails(value) {
            return value.split(/[;,]/)
                .map(function (email) {
                    return email.trim();
                })
                .filter(Boolean);
        }

        var toEmails = normalizeEmails(to);
        var ccEmails = normalizeEmails(cc);

        var toSet = new Set(
            toEmails.map(function (email) {
                return email.toLowerCase();
            })
        );

        ccEmails = ccEmails.filter(function (email) {
            return !toSet.has(email.toLowerCase());
        });

        if (!ccEmails.length) {
            throw new Error(
                'Enter at least one CC address different from the To recipients.'
            );
        }

        // 5. Generate files without downloading them locally.
        async function getSlipFile(type) {
            var response = await PEEI.raw(
                'POST',
                '/slip/' + type,
                {
                    quoteId: SLIP.quoteId,
                    quotationId: SLIP.quotationId
                }
            );

            if (!response.ok) {
                var errorMessage = '';

                try {
                    var result = await response.json();
                    errorMessage = result.message || '';
                } catch (_) { }

                throw new Error(
                    errorMessage ||
                    type.toUpperCase() +
                    ' generation failed (' + response.status + ').'
                );
            }

            var blob = await response.blob();

            if (!blob.size) {
                throw new Error(
                    type.toUpperCase() + ' file is empty.'
                );
            }

            var quoteNumber =
                (SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId;

            var extension = type === 'excel' ? 'xlsx' : 'pdf';

            return {
                name: 'PEEI_GenerateSlip_' +
                    quoteNumber + '.' + extension,

                contentType: type === 'excel'
                    ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                    : 'application/pdf',

                blob: blob
            };
        }

        // 6. Prepare selected attachments.
        var files = [];

        if (MAIL.excel) {
            files.push(await getSlipFile('excel'));
        }

        if (MAIL.pdf) {
            files.push(await getSlipFile('pdf'));
        }

        // Simple Graph attachment endpoint: maximum 3 MB per file.
        var maxSimpleAttachmentBytes = 3 * 1024 * 1024;

        for (var i = 0; i < files.length; i++) {
            if (files[i].blob.size > maxSimpleAttachmentBytes) {
                throw new Error(
                    files[i].name +
                    ' exceeds 3 MB. A Graph upload-session flow is required.'
                );
            }
        }

        // 7. Create the email message.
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

        var createResponse = await fetch(
            'https://graph.microsoft.com/v1.0/me/messages',
            {
                method: 'POST',
                headers: headers,
                body: JSON.stringify(message)
            }
        );

        if (!createResponse.ok) {
            throw new Error(
                'Draft creation failed (' +
                createResponse.status + '): ' +
                await createResponse.text()
            );
        }

        var draft = await createResponse.json();

        if (!draft.id) {
            throw new Error(
                'Outlook did not return the email draft ID.'
            );
        }

        // 8. Convert each file to Base64.
        function blobToBase64(blob) {
            return new Promise(function (resolve, reject) {
                var reader = new FileReader();

                reader.onload = function () {
                    var dataUrl = reader.result;

                    resolve(
                        dataUrl.substring(dataUrl.indexOf(',') + 1)
                    );
                };

                reader.onerror = function () {
                    reject(new Error('Unable to read attachment.'));
                };

                reader.readAsDataURL(blob);
            });
        }

        // 9. Attach the selected Excel/PDF files.
        for (var j = 0; j < files.length; j++) {
            var file = files[j];
            var base64Content = await blobToBase64(file.blob);

            var attachment = {
                '@odata.type': '#microsoft.graph.fileAttachment',
                name: file.name,
                contentType: file.contentType,
                contentBytes: base64Content
            };

            var attachmentResponse = await fetch(
                'https://graph.microsoft.com/v1.0/me/messages/' +
                encodeURIComponent(draft.id) + '/attachments',
                {
                    method: 'POST',
                    headers: headers,
                    body: JSON.stringify(attachment)
                }
            );

            if (!attachmentResponse.ok) {
                throw new Error(
                    'Draft was created, but attaching ' +
                    file.name + ' failed (' +
                    attachmentResponse.status + '): ' +
                    await attachmentResponse.text()
                );
            }
        }

        // 10. Open Outlook compose link after attachments are added.
        closeMailPopup();

        var composeUrl =
            'https://outlook.office.com/mail/deeplink/compose/' +
            encodeURIComponent(draft.id);

        outlookWindow.location.replace(composeUrl);

        if (window.Swal) {
            Swal.fire({
                icon: 'success',
                title: 'Email Prepared',
                text:
                    'The email and selected attachments have been prepared. ' +
                    'Please verify the Outlook window before sending.',
                confirmButtonColor: '#0638bd'
            });
        } else {
            alert(
                'Email prepared. Please verify the Outlook window before sending.'
            );
        }

    } catch (e) {
        console.error('Graph mail compose error:', e);

        if (outlookWindow && !outlookWindow.closed) {
            outlookWindow.close();
        }

        byId('lblMailError').textContent =
            'Unable to prepare Outlook email: ' +
            (e.message || 'Unknown error');

    } finally {
        byId('mailLoadingOverlay').style.display = 'none';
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

    ['txtMailTo', 'txtMailCC'].forEach(function(id) {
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

    document.addEventListener('click', function(e) {
        if (!e.target.closest || e.target.closest('.mail-field')) { return; }
        hideMailSuggestions('txtMailTo');
        hideMailSuggestions('txtMailCC');
    });
}

function resetMailRecipientSearch() {
    Object.keys(MAIL_SEARCH.states).forEach(function(id) {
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

    state.timer = window.setTimeout(async function() {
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

    var normalized = (recipients || []).map(function(r) {
        return {
            emailAddress: r.emailAddress || r.EmailAddress || '',
            groupName: r.groupName || r.GroupName || '',
            displayName: r.displayName || r.DisplayName || ''
        };
    }).filter(function(r) { return r.emailAddress; });

    // Group suggestions: group name contains the typed text -> add all its emails
    var groups = {}, groupOrder = [];
    normalized.forEach(function(r) {
        var g = r.groupName.trim().toLowerCase();
        if (!g || g.indexOf(termLower) < 0) { return; }
        if (!groups[g]) { groups[g] = { name: r.groupName.trim(), addresses: {}, order: [] }; groupOrder.push(g); }
        var a = r.emailAddress.toLowerCase();
        if (!groups[g].addresses[a]) { groups[g].addresses[a] = r.emailAddress; groups[g].order.push(a); }
    });
    groupOrder.forEach(function(g) {
        var grp = groups[g];
        var emails = grp.order.map(function(a) { return grp.addresses[a]; });
        addMailSuggestion(list, 'Group: ' + grp.name, emails.length + ' email recipient(s)',
            function() { addSelectedMailRecipients(input, emails); });
    });

    // Individual suggestions (unique by email)
    var seen = {};
    normalized.forEach(function(r) {
        var a = r.emailAddress.toLowerCase();
        if (seen[a]) { return; }
        seen[a] = true;
        var label = r.displayName ? r.displayName + ' <' + r.emailAddress + '>' : r.emailAddress;
        addMailSuggestion(list, label, r.groupName,
            function() { addSelectedMailRecipients(input, [r.emailAddress]); });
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

function addSelectedMailRecipients(input, addresses) {
    var value = input.value;
    var sep = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
    var preceding = sep < 0 ? [] : value.slice(0, sep).split(/[;,]/).map(function(a) { return a.trim(); }).filter(Boolean);
    var map = {}, order = [];
    preceding.concat(addresses).forEach(function(a) {
        var n = (a || '').trim();
        if (!n) { return; }
        var k = n.toLowerCase();
        if (!map[k]) { map[k] = n; order.push(k); }
    });
    input.value = order.length ? order.map(function(k) { return map[k]; }).join('; ') + '; ' : '';
    hideMailSuggestions(input.id);
    input.focus();
}

document.addEventListener('click', function(e) { if (e.target && e.target.id === 'mailOverlay') closeMailPopup(); });
document.addEventListener('keydown', function(e) {
    if (e.key === 'Escape' && byId('mailPopup').style.display === 'block') {
        var open = ['txtMailTo', 'txtMailCC'].filter(function(id) { var l = byId(id + 'Suggestions'); return l && l.style.display === 'block'; });
        if (open.length) { open.forEach(hideMailSuggestions); } else { closeMailPopup(); }
    }
});