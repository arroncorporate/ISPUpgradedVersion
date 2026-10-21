// (function () {
//     'use strict';

//     const $ = id => document.getElementById(id);
//     const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
//     const getJwtToken = () =>
//         sessionStorage.getItem('authToken') || localStorage.getItem('authToken') || '';
//     const params = new URLSearchParams(window.location.search);
//     // SAT only keys off QuotationId (unlike CGL's two-level QuoteId/QuotationId).
//     // quoteId/info are kept only to round-trip the back-to-quotation link.
//     const quotationId = Number(params.get('quotationId') || params.get('quoteId'));
//     const infoParam = params.get('info') ?? '0';
//     const slipGeneratedKey = `sat-slip-generated:${quotationId}`;
//     let slip;
//     let allClauses = [];
//     const emailSearchStates = new Map();
//     const emailRecipientCache = new Map();

//     // Attachment state for the mail dialog — controls which file(s) get
//     // downloaded for the user to manually attach in Outlook. Nothing is
//     // deleted or persisted server-side; this only decides which export
//     // calls get made.
//     let attachmentState = { excel: true, pdf: true };

//     document.addEventListener('DOMContentLoaded', initialize);

//     async function initialize() {
//         if (!loginId || !getJwtToken()) {
//             sessionStorage.clear();
//             localStorage.removeItem('authToken');
//             window.location.replace('/AdminLogin.html');
//             return;
//         }
//         if (!Number.isInteger(quotationId) || quotationId <= 0) {
//             showMessage('A valid quotation reference is required.', false);
//             return;
//         }

//         $('welcomeUser').textContent =
//             sessionStorage.getItem('loginName') ||
//             sessionStorage.getItem('welcomeUser') ||
//             sessionStorage.getItem('UserID') ||
//             'Welcome';
//         $('logoutBtn').addEventListener('click', () => {
//             sessionStorage.clear();
//             localStorage.removeItem('authToken');
//             window.location.replace('/AdminLogin.html');
//         });
//         $('backToQuote').href =
//             `/SAT/SAT_PremiumCalc.html?info=${encodeURIComponent(infoParam)}&quoteId=${encodeURIComponent(quotationId)}&quotationId=${encodeURIComponent(quotationId)}`;
//         bindActions();

//         try {
//             showMessage('Loading quotation slip...', true);
//             const [quote, clauses] = await Promise.all([
//                 request(`/api/sat/quotes/${quotationId}`),
//                 request('/api/sat/lookups/clauses')
//             ]);
//             allClauses = clauses;
//             slip = { quote, clauses: selectedClauseNames(quote) };
//             renderSlip();
//             $('slipActions').hidden = false;

//             const isAlreadyGenerated = isSlipGeneratedCached();
//             if (!isAlreadyGenerated) {
//                 await request(`/api/sat/slips/${quotationId}/mark-generated?quotationId=${quotationId}`, {
//                     method: 'POST'
//                 });
//                 cacheSlipGenerated();
//             }
//             showMessage('', true);
//         } catch (error) {
//             showMessage(error.message, false);
//         }
//     }

//     function isSlipGeneratedCached() {
//         try {
//             return localStorage.getItem(slipGeneratedKey) === 'true';
//         } catch (error) {
//             console.warn('Unable to read cached SAT slip status.', error);
//             return false;
//         }
//     }

//     function cacheSlipGenerated() {
//         try {
//             localStorage.setItem(slipGeneratedKey, 'true');
//         } catch (error) {
//             console.warn('Unable to cache SAT slip status.', error);
//         }
//     }

//     function bindActions() {
//         $('exportExcel').addEventListener('click', () => exportDocument('xlsx'));
//         $('printSlip').addEventListener('click', printSlip);
//         $('exportWord').addEventListener('click', () => exportDocument('doc'));
//         $('exportPdf').addEventListener('click', () => exportDocument('pdf'));
//         $('openEmail').addEventListener('click', openEmailDialog);
//         $('closeEmail').addEventListener('click', closeEmailDialog);
//         $('cancelEmail').addEventListener('click', closeEmailDialog);
//         ['mailTo', 'mailCc'].forEach(id => {
//             $(id).addEventListener('input', searchEmailRecipients);
//         });
//         $('emailForm').addEventListener('submit', sendEmail);
//         $('mailAttachments').addEventListener('click', onAttachmentRemoveClick);
//         document.addEventListener('keydown', event => {
//             if (event.key === 'Escape' && !$('mailOverlay').hidden)
//                 closeEmailDialog();
//         });
//         document.querySelectorAll('.sat-slip-section-head').forEach(button => {
//             button.addEventListener('click', () => {
//                 const section = button.closest('.sat-slip-section');
//                 const expanded = button.getAttribute('aria-expanded') === 'true';
//                 button.setAttribute('aria-expanded', String(!expanded));
//                 section.classList.toggle('collapsed', expanded);
//                 section.querySelector('.sat-slip-section-content').hidden = expanded;
//                 section.querySelector('.section-arrow').textContent = expanded ? '⌄' : '⌃';
//             });
//         });
//     }

//     // ═══════════════════════════════════════════════════════════════════
//     // EMAIL DIALOG
//     // ═══════════════════════════════════════════════════════════════════

//     function openEmailDialog() {
//         $('mailError').hidden = true;
//         $('mailError').textContent = '';

//         attachmentState = { excel: true, pdf: true };
//         $('attachExcelName').textContent = `SAT_GenerateSlip_${quotationId}.xlsx`;
//         $('attachPdfName').textContent = `SAT_GenerateSlip_${quotationId}.pdf`;
//         $('attachExcelRow').hidden = false;
//         $('attachPdfRow').hidden = false;
//         $('mailAttachmentsEmpty').hidden = true;

//         $('mailOverlay').hidden = false;
//         $('mailTo').focus();
//     }

//     function onAttachmentRemoveClick(event) {
//         const button = event.target.closest('.sat-mail-attachment-remove');
//         if (!button) return;

//         const kind = button.dataset.attachment; // 'excel' | 'pdf'
//         attachmentState[kind] = false;
//         $(kind === 'excel' ? 'attachExcelRow' : 'attachPdfRow').hidden = true;

//         $('mailAttachmentsEmpty').hidden = attachmentState.excel || attachmentState.pdf;
//         showEmailError('');
//     }

//     function closeEmailDialog() {
//         emailSearchStates.forEach(state => {
//             window.clearTimeout(state.timer);
//             state.controller?.abort();
//         });
//         emailSearchStates.clear();
//         ['mailTo', 'mailCc'].forEach(id => {
//             $(`${id}Suggestions`).hidden = true;
//             $(id).setAttribute('aria-expanded', 'false');
//         });
//         $('mailOverlay').hidden = true;
//     }

//     function searchEmailRecipients(event) {
//         const input = event.currentTarget;
//         const list = $(`${input.id}Suggestions`);
//         const state = emailSearchStates.get(input.id) ?? {};
//         window.clearTimeout(state.timer);
//         state.controller?.abort();
//         state.controller = null;
//         emailSearchStates.set(input.id, state);

//         const searchTerm = input.value.split(/[;,]/).pop().trim();
//         list.replaceChildren();
//         list.hidden = true;
//         input.setAttribute('aria-expanded', 'false');
//         if (searchTerm.length < 2)
//             return;

//         const cacheKey = searchTerm.toLocaleLowerCase();
//         if (emailRecipientCache.has(cacheKey)) {
//             renderEmailSuggestions(input, emailRecipientCache.get(cacheKey), searchTerm);
//             return;
//         }

//         state.timer = window.setTimeout(async () => {
//             state.controller = new AbortController();
//             try {
//                 const recipients = await request(
//                     `/api/sat/email-recipients?searchTerm=${encodeURIComponent(searchTerm)}`,
//                     { signal: state.controller.signal });
//                 if (input.value.split(/[;,]/).pop().trim().toLocaleLowerCase() !== cacheKey)
//                     return;
//                 emailRecipientCache.set(cacheKey, recipients);
//                 if (emailRecipientCache.size > 50)
//                     emailRecipientCache.delete(emailRecipientCache.keys().next().value);
//                 renderEmailSuggestions(input, recipients, searchTerm);
//             } catch (error) {
//                 if (error.name === 'AbortError')
//                     return;
//                 renderEmailSuggestionMessage(input, 'Unable to search email recipients.');
//             }
//         }, 450);
//         emailSearchStates.set(input.id, state);
//     }

//     function renderEmailSuggestions(input, recipients, searchTerm) {
//         const list = $(`${input.id}Suggestions`);
//         list.replaceChildren();
//         const normalized = recipients.map(recipient => ({
//             emailAddress: recipient.emailAddress ?? recipient.EmailAddress ?? '',
//             groupName: recipient.groupName ?? recipient.GroupName ?? '',
//             displayName: recipient.displayName ?? recipient.DisplayName ?? ''
//         })).filter(recipient => recipient.emailAddress);
//         const groups = new Map();

//         normalized.forEach(recipient => {
//             const key = recipient.groupName.trim().toLocaleLowerCase();
//             if (!key || !key.includes(searchTerm.toLocaleLowerCase()))
//                 return;
//             if (!groups.has(key))
//                 groups.set(key, { name: recipient.groupName.trim(), addresses: new Map() });
//             groups.get(key).addresses.set(recipient.emailAddress.toLocaleLowerCase(), recipient.emailAddress);
//         });

//         groups.forEach(group => {
//             addEmailSuggestion(
//                 input,
//                 `Group: ${group.name}`,
//                 `${group.addresses.size} email recipient(s)`,
//                 () => addSelectedRecipients(input, [...group.addresses.values()]));
//         });

//         const uniqueRecipients = new Map();
//         normalized.forEach(recipient => {
//             const key = recipient.emailAddress.toLocaleLowerCase();
//             if (!uniqueRecipients.has(key))
//                 uniqueRecipients.set(key, recipient);
//         });
//         uniqueRecipients.forEach(recipient => {
//             const label = recipient.displayName
//                 ? `${recipient.displayName} <${recipient.emailAddress}>`
//                 : recipient.emailAddress;
//             addEmailSuggestion(
//                 input,
//                 label,
//                 recipient.groupName,
//                 () => addSelectedRecipients(input, [recipient.emailAddress]));
//         });

//         if (!list.childElementCount)
//             renderEmailSuggestionMessage(input, 'No matching email recipients found.');
//         else
//             showEmailSuggestions(input, list);
//     }

//     function addEmailSuggestion(input, label, detail, onSelect) {
//         const button = document.createElement('button');
//         button.type = 'button';
//         button.className = 'sat-mail-suggestion';
//         button.setAttribute('role', 'option');
//         const title = document.createElement('strong');
//         title.textContent = label;
//         button.appendChild(title);
//         if (detail) {
//             const description = document.createElement('small');
//             description.textContent = detail;
//             button.appendChild(description);
//         }
//         button.addEventListener('click', onSelect);
//         const list = $(`${input.id}Suggestions`);
//         list.appendChild(button);
//         showEmailSuggestions(input, list);
//     }

//     function renderEmailSuggestionMessage(input, message) {
//         const list = $(`${input.id}Suggestions`);
//         list.replaceChildren();
//         const text = document.createElement('div');
//         text.className = 'sat-mail-suggestion';
//         text.textContent = message;
//         list.appendChild(text);
//         showEmailSuggestions(input, list);
//     }

//     function showEmailSuggestions(input, list) {
//         list.hidden = false;
//         input.setAttribute('aria-expanded', 'true');
//     }

//     function addSelectedRecipients(input, addresses) {
//         const value = input.value;
//         const separatorIndex = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
//         const precedingRecipients = separatorIndex < 0
//             ? []
//             : value.slice(0, separatorIndex).split(/[;,]/).map(address => address.trim()).filter(Boolean);
//         const recipients = new Map();
//         [...precedingRecipients, ...addresses].forEach(address => {
//             const normalized = address.trim();
//             if (normalized)
//                 recipients.set(normalized.toLocaleLowerCase(), normalized);
//         });
//         input.value = recipients.size ? `${[...recipients.values()].join('; ')}; ` : '';
//         $(`${input.id}Suggestions`).hidden = true;
//         input.setAttribute('aria-expanded', 'false');
//         input.focus();
//     }

//     // ═══════════════════════════════════════════════════════════════════
//     // SEND MAIL — opens an Outlook Web compose window pre-filled with
//     // To/CC/Subject/Body, using whichever Outlook identity the user is
//     // currently signed into in this browser. There is deliberately no
//     // server-side SMTP call here: a shared SMTP account can never "be"
//     // the signed-in user, so the only way to send "as Arpit" is for
//     // Arpit's own already-authenticated Outlook session to do the
//     // sending. The app's job stops at downloading the attachments and
//     // opening the pre-filled compose window; the user attaches the
//     // downloaded file(s) and clicks Send themselves.
//     // ═══════════════════════════════════════════════════════════════════

//     async function sendEmail(event) {
//         event.preventDefault();

//         const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
//         const cc = $('mailCc').value.trim().replace(/[;,]\s*$/, '');
//         const subject = $('mailSubject').value.trim();
//         const message = $('mailMessage').value;

//         if (!to) {
//             showEmailError('Enter at least one recipient or select a group.');
//             $('mailTo').focus();
//             return;
//         }
//         if (!subject) {
//             showEmailError('Subject is required.');
//             $('mailSubject').focus();
//             return;
//         }
//         if (!attachmentState.excel && !attachmentState.pdf) {
//             showEmailError('Select at least one attachment to send.');
//             return;
//         }

//         const validEmail = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
//         const allAddresses = [...to.split(/[;,]/), ...cc.split(/[;,]/)]
//             .map(email => email.trim())
//             .filter(Boolean);
//         if (!allAddresses.every(email => validEmail.test(email))) {
//             showEmailError('Please enter valid email addresses in To and CC.');
//             return;
//         }

//         // Opened synchronously from the click so the browser doesn't treat
//         // it as a popup and block it.
//         const outlookWindow = window.open('about:blank', '_blank');
//         if (!outlookWindow) {
//             showEmailError('Outlook could not be opened. Please allow pop-ups for this site.');
//             return;
//         }

//         const button = $('sendEmail');
//         button.disabled = true;
//         button.textContent = 'Preparing Outlook...';
//         showEmailError('');

//         try {
//             if (!loginId) {
//                 outlookWindow.close();
//                 window.location.replace('/AdminLogin.html');
//                 return;
//             }

//             // Download only the attachments the user kept via the × remove
//             // buttons, through the existing authenticated export endpoint.
//             if (attachmentState.excel) {
//                 await downloadSlip('xlsx');
//                 await new Promise(resolve => setTimeout(resolve, 500));
//             }
//             if (attachmentState.pdf) {
//                 await downloadSlip('pdf');
//             }

//             const outlookTo = to.replace(/[;,]\s*/g, ',');
//             const outlookCc = cc.replace(/[;,]\s*/g, ',');
//             const cleanMessage = message
//                 .replace(/\r\n/g, '\n')
//                 .replace(/\r/g, '\n')
//                 .replace(/[ \t]+\n/g, '\n')
//                 .trim();

//             const outlookParams = [
//                 'to=' + encodeURIComponent(outlookTo),
//                 'subject=' + encodeURIComponent(subject),
//                 'body=' + encodeURIComponent(cleanMessage)
//             ];
//             if (outlookCc) {
//                 outlookParams.push('cc=' + encodeURIComponent(outlookCc));
//             }

//             const outlookUrl =
//                 'https://outlook.office.com/mail/deeplink/compose?' + outlookParams.join('&');
//             outlookWindow.location.replace(outlookUrl);

//             closeEmailDialog();

//             const attachmentLabel = attachmentState.excel && attachmentState.pdf
//                 ? 'The Excel and PDF files have'
//                 : attachmentState.excel
//                     ? 'The Excel file has'
//                     : 'The PDF file has';

//             if (window.Swal) {
//                 await window.Swal.fire({
//                     icon: 'info',
//                     title: 'Outlook Draft Prepared',
//                     html: `${attachmentLabel} been downloaded. ` +
//                         'In Outlook, attach the file(s), review the email, and click Send.',
//                     confirmButtonColor: '#0739b8'
//                 });
//             } else {
//                 showMessage(
//                     `Outlook opened. Attach the downloaded ${attachmentState.excel && attachmentState.pdf ? 'Excel and PDF files' : attachmentState.excel ? 'Excel file' : 'PDF file'} before sending.`,
//                     true);
//             }
//         } catch (error) {
//             if (!outlookWindow.closed) {
//                 outlookWindow.close();
//             }
//             showEmailError(error.message || 'Unable to prepare the Outlook draft.');
//         } finally {
//             button.disabled = false;
//             button.textContent = 'Send Mail';
//         }
//     }

//     function showEmailError(message) {
//         const element = $('mailError');
//         element.textContent = message;
//         element.hidden = !message;
//     }

//     // ═══════════════════════════════════════════════════════════════════
//     // EXPORT — downloadSlip() is the shared core: fetches the file and
//     // triggers the browser download, throwing on failure. exportDocument()
//     // wraps it with the Export-button UI (disable/enable, success/error
//     // toast). sendEmail() calls downloadSlip() directly so a failed
//     // download properly aborts the Outlook flow instead of being
//     // silently swallowed.
//     // ═══════════════════════════════════════════════════════════════════

//     async function downloadSlip(format) {
//         const token = getJwtToken();
//         if (!token) {
//             sessionStorage.clear();
//             localStorage.removeItem('authToken');
//             window.location.replace('/AdminLogin.html');
//             throw new Error('Your login token is missing or expired. Please log in again.');
//         }
//         const response = await fetch(
//             `/api/sat/slips/${quotationId}/export?format=${format}`,
//             { headers: { 'X-Login-Id': loginId, 'Authorization': `Bearer ${token}` } });
//         if (!response.ok) {
//             const body = await response.json().catch(() => null);
//             throw new Error(body?.message || body?.title || `Export failed (${response.status}).`);
//         }

//         const file = await response.blob();
//         if (file.size === 0)
//             throw new Error(`The ${format.toUpperCase()} document is empty.`);

//         const downloadUrl = URL.createObjectURL(file);
//         const link = document.createElement('a');
//         link.href = downloadUrl;
//         link.download = getExportFileName(response, format);
//         document.body.appendChild(link);
//         link.click();
//         link.remove();
//         window.setTimeout(() => URL.revokeObjectURL(downloadUrl), 1000);
//     }

//     async function exportDocument(format) {
//         const buttonId = { xlsx: 'exportExcel', doc: 'exportWord', pdf: 'exportPdf' }[format];
//         const button = $(buttonId);
//         button.disabled = true;
//         try {
//             await downloadSlip(format);
//             const formatName = format === 'xlsx' ? 'Excel workbook' :
//                 format === 'doc' ? 'Word document' : 'PDF document';
//             showMessage(`${formatName} downloaded.`, true);
//         } catch (error) {
//             showMessage(error.message, false, `${format.toUpperCase()} export failed`);
//         } finally {
//             button.disabled = false;
//         }
//     }

//     function getExportFileName(response, format) {
//         const disposition = response.headers.get('Content-Disposition') || '';
//         const encodedName = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
//         const plainName = /filename="?([^";]+)"?/i.exec(disposition)?.[1];
//         if (encodedName) {
//             try { return decodeURIComponent(encodedName); }
//             catch { return `SAT_GenerateSlip_${quotationId}.${format}`; }
//         }
//         return plainName || `SAT_GenerateSlip_${quotationId}.${format}`;
//     }

//     // ═══════════════════════════════════════════════════════════════════
//     // PRINT — isolated, self-built print container.
//     // ═══════════════════════════════════════════════════════════════════

//     function buildPrintDocument() {
//         const quote = slip.quote;
//         const title = $('slipTitle').textContent;
//         const rows = getRfqRowPairs(quote);
//         const rfqHtml = rows.map((row, index) => rfqRow(index + 1, row[0], row[1])).join('');
//         const locations = quote.annexureRows ?? quote.AnnexureRows ?? [];
//         const annexureHtml = locations.length ? buildAnnexureTableHtml(locations) : '';

//         return `
//             <div class="sat-slip-heading">
//                 <div class="sat-slip-heading-copy">
//                     <span class="sat-slip-heading-icon" aria-hidden="true">&#9881;</span>
//                     <div class="sat-slip-heading-text">
//                         <h1 class="sat-title">${escapeHtml(title)}</h1>
//                         <p>Create Insurance Slip for the SAT Quotation</p>
//                     </div>
//                 </div>
//             </div>
//             <section class="sat-slip-section">
//                 <div class="sat-slip-section-head"><span><b>1</b> RFQ-SAT</span></div>
//                 <div class="sat-slip-section-content">${rfqHtml}</div>
//             </section>
//             ${annexureHtml ? `
//             <section class="sat-slip-section">
//                 <div class="sat-slip-section-head"><span><b>2</b> ANNEXURE A</span></div>
//                 <div class="sat-slip-section-content">
//                     <h2>Location Wise Sum Insured Bifurcation</h2>
//                     <div class="sat-slip-table-wrap">${annexureHtml}</div>
//                 </div>
//             </section>` : ''}
//         `;
//     }

//     function printSlip() {
//         if (!slip) return;
//         $('satPrintRoot').innerHTML = buildPrintDocument();
//         window.print();
//     }

//     // ═══════════════════════════════════════════════════════════════════
//     // DATA / REQUESTS
//     // ═══════════════════════════════════════════════════════════════════

//     async function request(url, options = {}) {
//         const token = getJwtToken();
//         if (!token) {
//             sessionStorage.clear();
//             localStorage.removeItem('authToken');
//             window.location.replace('/AdminLogin.html');
//             throw new Error('Your login token is missing or expired. Please log in again.');
//         }
//         const response = await fetch(url, {
//             ...options,
//             headers: {
//                 'X-Login-Id': loginId,
//                 ...(options.headers || {}),
//                 'Authorization': `Bearer ${token}`
//             }
//         });
//         if (!response.ok) {
//             const body = await response.json().catch(() => null);
//             throw new Error(body?.message || body?.title || `Request failed (${response.status}).`);
//         }
//         return response.json();
//     }

//     function selectedClauseNames(quote) {
//         const csv = quote.clausesRequired ?? quote.ClausesRequired ?? '';
//         const ids = new Set(csv.split(',').map(id => id.trim()).filter(Boolean));
//         return allClauses
//             .filter(clause => ids.has(String(clause.clauseId ?? clause.ClauseId)))
//             .map(clause => clause.clauseName ?? clause.ClauseName);
//     }

//     // ═══════════════════════════════════════════════════════════════════
//     // RENDERING — shared builders used by both the live page and print
//     // ═══════════════════════════════════════════════════════════════════

//     function getRfqRowPairs(quote) {
//         const quoteNumberRaw = quote.quoteNumber ?? quote.QuoteNumber ?? '';
//         const quoteNumber = String(quoteNumberRaw).trim();

//         const rows = [];
//         rows.push(['Quote Number', escapeHtml(quoteNumber) || '<span class="sat-slip-empty">—</span>']);
//         rows.push(['Name of Insured', escapeHtml(quote.insuredName ?? quote.InsuredName ?? '')]);
//         rows.push(['Address of Insured', escapeHtml(quote.insuredAddress ?? quote.InsuredAddress ?? '').replace(/\r?\n/g, '<br>')]);
//         rows.push(['Insurance Company', escapeHtml(quote.insuranceCompanyName ?? quote.InsuranceCompanyName ?? '')]);
//         rows.push(['Period of Insurance', formatDateRange(quote)]);
//         rows.push(['Risk Location', escapeHtml(quote.riskLocation ?? quote.RiskLocation ?? '') || 'Various as per Annexure']);
//         rows.push(['Occupancy', escapeHtml(quote.occupancy ?? quote.Occupancy ?? '') || 'Various as per Annexure']);
//         rows.push(['Interest', escapeHtml(quote.interest ?? quote.Interest ?? '')]);
//         rows.push(['Sum Insured (Rs.)', formatAmount(quote.sumInsured ?? quote.SumInsured)]);
//         rows.push(['Loss Limit', escapeHtml(quote.lossLimit ?? quote.LossLimit ?? '')]);
//         rows.push(['Deductible(s)', escapeHtml(quote.deductibles ?? quote.Deductibles ?? '')]);
//         rows.push(['Claim History', escapeHtml(quote.claimHistory ?? quote.ClaimHistory ?? '') || 'NIL']);
//         rows.push(['Clauses Required', slip.clauses.length ? renderList(slip.clauses) : '']);
//         rows.push(['Notes', escapeHtml(quote.notes ?? quote.Notes ?? '').replace(/\r?\n/g, '<br>')]);
//         rows.push(['Premium (bef. GST) (Rs.)', formatAmount(quote.premiumBeforeGst ?? quote.PremiumBeforeGst)]);
//         rows.push(['GST (Rs.)', formatAmount(quote.gstAmount ?? quote.GstAmount)]);
//         rows.push(['Premium (incl. GST) (Rs.)', formatAmount(quote.premiumWithGst ?? quote.PremiumWithGst)]);
//         return rows;
//     }

//     function renderSlip() {
//         const quote = slip.quote;
//         const entityName = quote.entityName ?? quote.EntityName ?? '';
//         const title = `RFQ FOR RENEWAL OF ${(entityName || 'STAND-ALONE TERRORISM POLICY').toUpperCase()}`;
//         $('slipTitle').textContent = title;

//         const rows = getRfqRowPairs(quote);
//         $('rfqSection').hidden = false;
//         $('rfqContent').innerHTML = rows.map((row, index) => rfqRow(index + 1, row[0], row[1])).join('');

//         const locations = quote.annexureRows ?? quote.AnnexureRows ?? [];
//         $('annexSection').hidden = locations.length === 0;
//         if (locations.length) {
//             $('annexureContent').innerHTML = buildAnnexureTableHtml(locations);
//         }
//     }

//     function buildAnnexureTableHtml(locations) {
//         const headers = ['S.No', 'Insured', 'Location', 'Village/City', 'State', 'MD (Rs.)', 'BI (Rs.)', 'Total (Rs.)'];
//         const ordered = [...locations].sort((a, b) =>
//             Number(a.serialNo ?? a.SerialNo) - Number(b.serialNo ?? b.SerialNo));
//         let totalMd = 0;
//         let totalBi = 0;
//         const rows = ordered.map(location => {
//             const md = Number(location.materialDamage ?? location.MaterialDamage ?? 0);
//             const bi = Number(location.businessInterruption ?? location.BusinessInterruption ?? 0);
//             totalMd += md;
//             totalBi += bi;
//             return `<tr>
//                 <td class="num">${location.serialNo ?? location.SerialNo}</td>
//                 <td class="left">${escapeHtml(location.insuredName ?? location.InsuredName ?? '')}</td>
//                 <td class="left">${escapeHtml(location.locationAddress ?? location.LocationAddress ?? '').replace(/\r?\n/g, '<br>')}</td>
//                 <td>${escapeHtml(location.villageCity ?? location.VillageCity ?? '')}</td>
//                 <td>${escapeHtml(location.state ?? location.State ?? '')}</td>
//                 <td class="num">${formatAmount(md, 0)}</td>
//                 <td class="num">${formatAmount(bi, 0)}</td>
//                 <td class="num">${formatAmount(md + bi, 0)}</td>
//             </tr>`;
//         });
//         return `<table class="sat-slip-table sat-annexure-table">
//             <colgroup>
//                 <col style="width:5%"><col style="width:16%"><col style="width:20%">
//                 <col style="width:11%"><col style="width:9%"><col style="width:12%">
//                 <col style="width:12%"><col style="width:15%">
//             </colgroup>
//             <thead><tr>${headers.map(header => `<th>${escapeHtml(header)}</th>`).join('')}</tr></thead>
//             <tbody>${rows.join('')}</tbody>
//             <tfoot><tr>
//                 <td class="left" colspan="5">TOTAL</td>
//                 <td class="num">${formatAmount(totalMd, 0)}</td>
//                 <td class="num">${formatAmount(totalBi, 0)}</td>
//                 <td class="num">${formatAmount(totalMd + totalBi, 0)}</td>
//             </tr></tfoot>
//             </table>`;
//     }

//     function rfqRow(number, label, value) {
//         return `<div class="sat-slip-rfq-row"><span class="sat-slip-rfq-number">${number}</span>
//             <strong>${escapeHtml(label)}</strong><span>${value}</span></div>`;
//     }

//     function renderList(items) {
//         return `<ul class="sat-slip-list">${items.map(item => `<li>${escapeHtml(item)}</li>`).join('')}</ul>`;
//     }

//     function formatDateRange(quote) {
//         const start = quote.periodFrom ?? quote.PeriodFrom;
//         const end = quote.periodTo ?? quote.PeriodTo;
//         if (!start || !end) return '';
//         return `${formatDate(start)} to ${formatDate(end)}`;
//     }

//     function formatDate(value) {
//         const [year, month, day] = String(value).slice(0, 10).split('-').map(Number);
//         return new Date(Date.UTC(year, month - 1, day)).toLocaleDateString('en-GB', {
//             day: '2-digit', month: 'short', year: 'numeric', timeZone: 'UTC'
//         }).replace(/ /g, '-');
//     }

//     function formatAmount(value, decimals = 0) {
//         const amount = Number(value);
//         return Number.isFinite(amount)
//             ? new Intl.NumberFormat('en-IN', { minimumFractionDigits: decimals, maximumFractionDigits: decimals }).format(amount)
//             : '';
//     }

//     function showMessage(text, success, title = 'Unable to load slip', targetId = 'slipMessage') {
//         const message = $(targetId);
//         if (!text) {
//             message.hidden = true;
//             message.textContent = '';
//             return;
//         }
//         message.textContent = text;
//         message.className = `sat-message ${success ? 'success' : 'error'}`;
//         message.hidden = false;
//         if (!success && targetId === 'slipMessage' && window.Swal)
//             window.Swal.fire({ icon: 'error', title, text });
//     }

//     function escapeHtml(value) {
//         return String(value ?? '').replace(/[&<>"']/g, character => ({
//             '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
//         })[character]);
//     }
// })();


(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
    const getJwtToken = () =>
        sessionStorage.getItem('authToken') || localStorage.getItem('authToken') || '';
    const params = new URLSearchParams(window.location.search);
    // SAT only keys off QuotationId (unlike CGL's two-level QuoteId/QuotationId).
    // quoteId/info are kept only to round-trip the back-to-quotation link.
    const quotationId = Number(params.get('quotationId') || params.get('quoteId'));
    const infoParam = params.get('info') ?? '0';
    const slipGeneratedKey = `sat-slip-generated:${quotationId}`;
    let slip;
    let allClauses = [];
    const emailSearchStates = new Map();
    const emailRecipientCache = new Map();

    // Attachment state for the mail dialog — controls which file(s) get
    // downloaded for the user to manually attach in Outlook. Nothing is
    // deleted or persisted server-side; this only decides which export
    // calls get made.
    let attachmentState = { excel: true, pdf: true };

    document.addEventListener('DOMContentLoaded', initialize);

    async function initialize() {
        if (!loginId || !getJwtToken()) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            return;
        }
        if (!Number.isInteger(quotationId) || quotationId <= 0) {
            showMessage('A valid quotation reference is required.', false);
            return;
        }

        $('welcomeUser').textContent =
            sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID') ||
            'Welcome';
        $('logoutBtn').addEventListener('click', () => {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
        });
        $('backToQuote').href =
            `/SAT/sat-premium-calc.html?info=${encodeURIComponent(infoParam)}&quoteId=${encodeURIComponent(quotationId)}&quotationId=${encodeURIComponent(quotationId)}`;
        bindActions();

        try {
            showMessage('Loading quotation slip...', true);
            const [quote, clauses] = await Promise.all([
                request(`/api/sat/quotes/${quotationId}`),
                request('/api/sat/lookups/clauses')
            ]);
            allClauses = clauses;
            slip = { quote, clauses: selectedClauseNames(quote) };
            renderSlip();
            $('slipActions').hidden = false;

            const isAlreadyGenerated = isSlipGeneratedCached();
            if (!isAlreadyGenerated) {
                await request(`/api/sat/slips/${quotationId}/mark-generated?quotationId=${quotationId}`, {
                    method: 'POST'
                });
                cacheSlipGenerated();
            }
            showMessage('', true);
        } catch (error) {
            showMessage(error.message, false);
        }
    }

    function isSlipGeneratedCached() {
        try {
            return localStorage.getItem(slipGeneratedKey) === 'true';
        } catch (error) {
            console.warn('Unable to read cached SAT slip status.', error);
            return false;
        }
    }

    function cacheSlipGenerated() {
        try {
            localStorage.setItem(slipGeneratedKey, 'true');
        } catch (error) {
            console.warn('Unable to cache SAT slip status.', error);
        }
    }

    function bindActions() {
        $('exportExcel').addEventListener('click', () => exportDocument('xlsx'));
        $('printSlip').addEventListener('click', printSlip);
        $('exportWord').addEventListener('click', () => exportDocument('doc'));
        $('exportPdf').addEventListener('click', () => exportDocument('pdf'));
        $('openEmail').addEventListener('click', openEmailDialog);
        $('closeEmail').addEventListener('click', closeEmailDialog);
        $('cancelEmail').addEventListener('click', closeEmailDialog);
        ['mailTo', 'mailCc'].forEach(id => {
            $(id).addEventListener('input', searchEmailRecipients);
        });
        $('emailForm').addEventListener('submit', sendEmail);
        $('mailAttachments').addEventListener('click', onAttachmentRemoveClick);
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && !$('mailOverlay').hidden)
                closeEmailDialog();
        });
        document.querySelectorAll('.sat-slip-section-head').forEach(button => {
            button.addEventListener('click', () => {
                const section = button.closest('.sat-slip-section');
                const expanded = button.getAttribute('aria-expanded') === 'true';
                button.setAttribute('aria-expanded', String(!expanded));
                section.classList.toggle('collapsed', expanded);
                section.querySelector('.sat-slip-section-content').hidden = expanded;
                section.querySelector('.section-arrow').textContent = expanded ? '⌄' : '⌃';
            });
        });
    }

    // ═══════════════════════════════════════════════════════════════════
    // EMAIL DIALOG
    // ═══════════════════════════════════════════════════════════════════

    function openEmailDialog() {
        $('mailError').hidden = true;
        $('mailError').textContent = '';

        attachmentState = { excel: true, pdf: true };
        $('attachExcelName').textContent = `SAT_GenerateSlip_${quotationId}.xlsx`;
        $('attachPdfName').textContent = `SAT_GenerateSlip_${quotationId}.pdf`;
        $('attachExcelRow').hidden = false;
        $('attachPdfRow').hidden = false;
        $('mailAttachmentsEmpty').hidden = true;

        $('mailOverlay').hidden = false;
        $('mailTo').focus();
    }

    function onAttachmentRemoveClick(event) {
        const button = event.target.closest('.sat-mail-attachment-remove');
        if (!button) return;

        const kind = button.dataset.attachment; // 'excel' | 'pdf'
        attachmentState[kind] = false;
        $(kind === 'excel' ? 'attachExcelRow' : 'attachPdfRow').hidden = true;

        $('mailAttachmentsEmpty').hidden = attachmentState.excel || attachmentState.pdf;
        showEmailError('');
    }

    function closeEmailDialog() {
        emailSearchStates.forEach(state => {
            window.clearTimeout(state.timer);
            state.controller?.abort();
        });
        emailSearchStates.clear();
        ['mailTo', 'mailCc'].forEach(id => {
            $(`${id}Suggestions`).hidden = true;
            $(id).setAttribute('aria-expanded', 'false');
        });
        $('mailOverlay').hidden = true;
    }

    function searchEmailRecipients(event) {
        const input = event.currentTarget;
        const list = $(`${input.id}Suggestions`);
        const state = emailSearchStates.get(input.id) ?? {};
        window.clearTimeout(state.timer);
        state.controller?.abort();
        state.controller = null;
        emailSearchStates.set(input.id, state);

        const searchTerm = input.value.split(/[;,]/).pop().trim();
        list.replaceChildren();
        list.hidden = true;
        input.setAttribute('aria-expanded', 'false');
        if (searchTerm.length < 2)
            return;

        const cacheKey = searchTerm.toLocaleLowerCase();
        if (emailRecipientCache.has(cacheKey)) {
            renderEmailSuggestions(input, emailRecipientCache.get(cacheKey), searchTerm);
            return;
        }

        state.timer = window.setTimeout(async () => {
            state.controller = new AbortController();
            try {
                const recipients = await request(
                    `/api/sat/email-recipients?searchTerm=${encodeURIComponent(searchTerm)}`,
                    { signal: state.controller.signal });
                if (input.value.split(/[;,]/).pop().trim().toLocaleLowerCase() !== cacheKey)
                    return;
                emailRecipientCache.set(cacheKey, recipients);
                if (emailRecipientCache.size > 50)
                    emailRecipientCache.delete(emailRecipientCache.keys().next().value);
                renderEmailSuggestions(input, recipients, searchTerm);
            } catch (error) {
                if (error.name === 'AbortError')
                    return;
                renderEmailSuggestionMessage(input, 'Unable to search email recipients.');
            }
        }, 450);
        emailSearchStates.set(input.id, state);
    }

    function renderEmailSuggestions(input, recipients, searchTerm) {
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();
        const normalized = recipients.map(recipient => ({
            emailAddress: recipient.emailAddress ?? recipient.EmailAddress ?? '',
            groupName: recipient.groupName ?? recipient.GroupName ?? '',
            displayName: recipient.displayName ?? recipient.DisplayName ?? ''
        })).filter(recipient => recipient.emailAddress);
        const groups = new Map();

        normalized.forEach(recipient => {
            const key = recipient.groupName.trim().toLocaleLowerCase();
            if (!key || !key.includes(searchTerm.toLocaleLowerCase()))
                return;
            if (!groups.has(key))
                groups.set(key, { name: recipient.groupName.trim(), addresses: new Map() });
            groups.get(key).addresses.set(recipient.emailAddress.toLocaleLowerCase(), recipient.emailAddress);
        });

        groups.forEach(group => {
            addEmailSuggestion(
                input,
                `Group: ${group.name}`,
                `${group.addresses.size} email recipient(s)`,
                () => addSelectedRecipients(input, [...group.addresses.values()]));
        });

        const uniqueRecipients = new Map();
        normalized.forEach(recipient => {
            const key = recipient.emailAddress.toLocaleLowerCase();
            if (!uniqueRecipients.has(key))
                uniqueRecipients.set(key, recipient);
        });
        uniqueRecipients.forEach(recipient => {
            const label = recipient.displayName
                ? `${recipient.displayName} <${recipient.emailAddress}>`
                : recipient.emailAddress;
            addEmailSuggestion(
                input,
                label,
                recipient.groupName,
                () => addSelectedRecipients(input, [recipient.emailAddress]));
        });

        if (!list.childElementCount)
            renderEmailSuggestionMessage(input, 'No matching email recipients found.');
        else
            showEmailSuggestions(input, list);
    }

    function addEmailSuggestion(input, label, detail, onSelect) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'sat-mail-suggestion';
        button.setAttribute('role', 'option');
        const title = document.createElement('strong');
        title.textContent = label;
        button.appendChild(title);
        if (detail) {
            const description = document.createElement('small');
            description.textContent = detail;
            button.appendChild(description);
        }
        button.addEventListener('click', onSelect);
        const list = $(`${input.id}Suggestions`);
        list.appendChild(button);
        showEmailSuggestions(input, list);
    }

    function renderEmailSuggestionMessage(input, message) {
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();
        const text = document.createElement('div');
        text.className = 'sat-mail-suggestion';
        text.textContent = message;
        list.appendChild(text);
        showEmailSuggestions(input, list);
    }

    function showEmailSuggestions(input, list) {
        list.hidden = false;
        input.setAttribute('aria-expanded', 'true');
    }

    function addSelectedRecipients(input, addresses) {
        const value = input.value;
        const separatorIndex = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
        const precedingRecipients = separatorIndex < 0
            ? []
            : value.slice(0, separatorIndex).split(/[;,]/).map(address => address.trim()).filter(Boolean);
        const recipients = new Map();
        [...precedingRecipients, ...addresses].forEach(address => {
            const normalized = address.trim();
            if (normalized)
                recipients.set(normalized.toLocaleLowerCase(), normalized);
        });
        input.value = recipients.size ? `${[...recipients.values()].join('; ')}; ` : '';
        $(`${input.id}Suggestions`).hidden = true;
        input.setAttribute('aria-expanded', 'false');
        input.focus();
    }

    // ═══════════════════════════════════════════════════════════════════
    // SEND MAIL — opens an Outlook Web compose window pre-filled with
    // To/CC/Subject/Body, using whichever Outlook identity the user is
    // currently signed into in this browser. There is deliberately no
    // server-side SMTP call here: a shared SMTP account can never "be"
    // the signed-in user, so the only way to send "as Arpit" is for
    // Arpit's own already-authenticated Outlook session to do the
    // sending. The app's job stops at downloading the attachments and
    // opening the pre-filled compose window; the user attaches the
    // downloaded file(s) and clicks Send themselves.
    // ═══════════════════════════════════════════════════════════════════

    async function sendEmail(event) {
        event.preventDefault();

        const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
        const cc = $('mailCc').value.trim().replace(/[;,]\s*$/, '');
        const subject = $('mailSubject').value.trim();
        const message = $('mailMessage').value;

        const normalizeEmails = value =>
            (value || '').split(/[;,]/).map(email => email.trim()).filter(Boolean);

        const toEmails = normalizeEmails(to);
        const ccEmails = normalizeEmails(cc);

        if (!toEmails.length) {
            showEmailError('Enter at least one recipient or select a group.');
            $('mailTo').focus();
            return;
        }

        const validEmail = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
        if (![...toEmails, ...ccEmails].every(email => validEmail.test(email))) {
            showEmailError('Please enter valid email addresses in To and CC.');
            return;
        }

        const toSet = new Set(toEmails.map(email => email.toLowerCase()));
        const duplicateCc = [...new Set(
            ccEmails.filter(email => toSet.has(email.toLowerCase()))
        )];

        if (duplicateCc.length) {
            const warning = `${duplicateCc.join(', ')} ${duplicateCc.length === 1 ? 'is' : 'are'} already present in To. Please remove ${duplicateCc.length === 1 ? 'this address' : 'these addresses'} from CC.`;
            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'warning',
                    title: 'Duplicate Email Address',
                    text: warning,
                    confirmButtonText: 'OK, I’ll Correct It',
                    confirmButtonColor: '#0739b8'
                });
            } else {
                alert(warning);
            }
            $('mailCc').focus();
            return;
        }

        if (!subject) {
            showEmailError('Subject is required.');
            $('mailSubject').focus();
            return;
        }
        if (!attachmentState.excel && !attachmentState.pdf) {
            showEmailError('Select at least one attachment to send.');
            return;
        }

        // Open a tab synchronously so the browser does not block the popup.
        const outlookWindow = window.open('about:blank', '_blank');
        if (!outlookWindow) {
            showEmailError('Outlook could not be opened. Please allow pop-ups for this site.');
            return;
        }

        const button = $('sendEmail');
        button.disabled = true;
        button.textContent = 'Preparing Outlook...';
        showEmailError('');

        try {
            if (!loginId || !getJwtToken()) {
                outlookWindow.close();
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                return;
            }

            // Use the current signed-in Microsoft 365 identity to create an Outlook draft.
            if (!window.msalReady || !window.msalInstance) {
                throw new Error(
                    'Microsoft authentication is not initialized. Check the existing MSAL library and msal-config.js.'
                );
            }

            const msal = await window.msalReady;
            let account = msal.getActiveAccount();

            if (!account) {
                const accounts = msal.getAllAccounts();
                account = accounts.length ? accounts[0] : null;
            }

            if (!account) {
                const loginResult = await msal.loginPopup({
                    scopes: ['User.Read', 'Mail.ReadWrite']
                });
                account = loginResult.account;
                if (account) msal.setActiveAccount(account);
            }

            if (!account) {
                throw new Error('Microsoft 365 sign-in was not completed.');
            }

            let tokenResult;
            try {
                tokenResult = await msal.acquireTokenSilent({
                    account,
                    scopes: ['User.Read', 'Mail.ReadWrite']
                });
            } catch (_) {
                tokenResult = await msal.acquireTokenPopup({
                    account,
                    scopes: ['User.Read', 'Mail.ReadWrite']
                });
            }

            if (!tokenResult?.accessToken) {
                throw new Error('Unable to obtain Microsoft Graph access token.');
            }

            const graphHeaders = {
                Authorization: `Bearer ${tokenResult.accessToken}`,
                'Content-Type': 'application/json'
            };

            // Fetch the selected SAT exports as blobs; keep JWT-authenticated export calls.
            async function getSlipFile(format) {
                const token = getJwtToken();
                const response = await fetch(
                    `/api/sat/slips/${quotationId}/export?format=${encodeURIComponent(format)}`,
                    {
                        headers: {
                            'X-Login-Id': loginId,
                            Authorization: `Bearer ${token}`
                        }
                    }
                );

                if (!response.ok) {
                    const body = await response.json().catch(() => null);
                    throw new Error(
                        body?.message || body?.title ||
                        `${format.toUpperCase()} export failed (${response.status}).`
                    );
                }

                const blob = await response.blob();
                if (!blob.size) {
                    throw new Error(`${format.toUpperCase()} export returned an empty file.`);
                }

                return {
                    name: getExportFileName(response, format),
                    contentType: format === 'xlsx'
                        ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                        : 'application/pdf',
                    blob
                };
            }

            const files = [];
            if (attachmentState.excel) files.push(await getSlipFile('xlsx'));
            if (attachmentState.pdf) files.push(await getSlipFile('pdf'));

            for (const file of files) {
                if (file.blob.size > 3 * 1024 * 1024) {
                    throw new Error(
                        `${file.name} exceeds 3 MB. A Microsoft Graph upload session is required for this attachment size.`
                    );
                }
            }

            const cleanMessage = message
                .replace(/\r\n/g, '\n')
                .replace(/\r/g, '\n')
                .replace(/[ \t]+\n/g, '\n')
                .trim();

            const graphMessage = {
                subject,
                body: {
                    contentType: 'Text',
                    content: cleanMessage
                },
                toRecipients: toEmails.map(address => ({
                    emailAddress: { address }
                })),
                ccRecipients: ccEmails.map(address => ({
                    emailAddress: { address }
                }))
            };

            const createResponse = await fetch(
                'https://graph.microsoft.com/v1.0/me/messages',
                {
                    method: 'POST',
                    headers: graphHeaders,
                    body: JSON.stringify(graphMessage)
                }
            );

            if (!createResponse.ok) {
                throw new Error(
                    `Outlook draft creation failed (${createResponse.status}): ` +
                    (await createResponse.text()).substring(0, 500)
                );
            }

            const draft = await createResponse.json();
            if (!draft.id) {
                throw new Error('Microsoft Graph did not return a draft ID.');
            }

            function blobToBase64(blob) {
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

            for (const file of files) {
                const attachmentResponse = await fetch(
                    `https://graph.microsoft.com/v1.0/me/messages/${encodeURIComponent(draft.id)}/attachments`,
                    {
                        method: 'POST',
                        headers: graphHeaders,
                        body: JSON.stringify({
                            '@odata.type': '#microsoft.graph.fileAttachment',
                            name: file.name,
                            contentType: file.contentType,
                            contentBytes: await blobToBase64(file.blob)
                        })
                    }
                );

                if (!attachmentResponse.ok) {
                    throw new Error(
                        `Attaching ${file.name} failed: ` +
                        (await attachmentResponse.text()).substring(0, 500)
                    );
                }
            }

            const outlookUrl =
                'https://outlook.office.com/mail/deeplink/compose/' +
                encodeURIComponent(draft.id);
            outlookWindow.location.replace(outlookUrl);
            closeEmailDialog();

            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'success',
                    title: 'Outlook Draft Prepared',
                    text: 'The selected SAT attachment(s) are included. Review the To, CC and email, then click Send.',
                    confirmButtonColor: '#0739b8'
                });
            } else {
                showMessage('Outlook draft prepared with the selected attachment(s). Review the email and click Send.', true);
            }
        } catch (error) {
            console.error('SAT Outlook draft error:', error);
            if (!outlookWindow.closed) outlookWindow.close();
            showEmailError(error.message || 'Unable to prepare the Outlook draft.');
        } finally {
            button.disabled = false;
            button.textContent = 'Send Mail';
        }
    }

    function showEmailError(message) {
        const element = $('mailError');
        element.textContent = message;
        element.hidden = !message;
    }

    // ═══════════════════════════════════════════════════════════════════
    // EXPORT — downloadSlip() is the shared core: fetches the file and
    // triggers the browser download, throwing on failure. exportDocument()
    // wraps it with the Export-button UI (disable/enable, success/error
    // toast). sendEmail() calls downloadSlip() directly so a failed
    // download properly aborts the Outlook flow instead of being
    // silently swallowed.
    // ═══════════════════════════════════════════════════════════════════

    async function downloadSlip(format) {
        const token = getJwtToken();
        if (!token) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your login token is missing or expired. Please log in again.');
        }
        const response = await fetch(
            `/api/sat/slips/${quotationId}/export?format=${format}`,
            { headers: { 'X-Login-Id': loginId, 'Authorization': `Bearer ${token}` } });
        if (!response.ok) {
            const body = await response.json().catch(() => null);
            throw new Error(body?.message || body?.title || `Export failed (${response.status}).`);
        }

        const file = await response.blob();
        if (file.size === 0)
            throw new Error(`The ${format.toUpperCase()} document is empty.`);

        const downloadUrl = URL.createObjectURL(file);
        const link = document.createElement('a');
        link.href = downloadUrl;
        link.download = getExportFileName(response, format);
        document.body.appendChild(link);
        link.click();
        link.remove();
        window.setTimeout(() => URL.revokeObjectURL(downloadUrl), 1000);
    }

    async function exportDocument(format) {
        const buttonId = { xlsx: 'exportExcel', doc: 'exportWord', pdf: 'exportPdf' }[format];
        const button = $(buttonId);
        button.disabled = true;
        try {
            await downloadSlip(format);
            const formatName = format === 'xlsx' ? 'Excel workbook' :
                format === 'doc' ? 'Word document' : 'PDF document';
            showMessage(`${formatName} downloaded.`, true);
        } catch (error) {
            showMessage(error.message, false, `${format.toUpperCase()} export failed`);
        } finally {
            button.disabled = false;
        }
    }

    function getExportFileName(response, format) {
        const disposition = response.headers.get('Content-Disposition') || '';
        const encodedName = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
        const plainName = /filename="?([^";]+)"?/i.exec(disposition)?.[1];
        if (encodedName) {
            try { return decodeURIComponent(encodedName); }
            catch { return `SAT_GenerateSlip_${quotationId}.${format}`; }
        }
        return plainName || `SAT_GenerateSlip_${quotationId}.${format}`;
    }

    // ═══════════════════════════════════════════════════════════════════
    // PRINT — isolated, self-built print container.
    // ═══════════════════════════════════════════════════════════════════

    function buildPrintDocument() {
        const quote = slip.quote;
        const title = $('slipTitle').textContent;
        const rows = getRfqRowPairs(quote);
        const rfqHtml = rows.map((row, index) => rfqRow(index + 1, row[0], row[1])).join('');
        const locations = quote.annexureRows ?? quote.AnnexureRows ?? [];
        const annexureHtml = locations.length ? buildAnnexureTableHtml(locations) : '';

        return `
            <div class="sat-slip-heading">
                <div class="sat-slip-heading-copy">
                    <span class="sat-slip-heading-icon" aria-hidden="true">&#9881;</span>
                    <div class="sat-slip-heading-text">
                        <h1 class="sat-title">${escapeHtml(title)}</h1>
                        <p>Create Insurance Slip for the SAT Quotation</p>
                    </div>
                </div>
            </div>
            <section class="sat-slip-section">
                <div class="sat-slip-section-head"><span><b>1</b> RFQ-SAT</span></div>
                <div class="sat-slip-section-content">${rfqHtml}</div>
            </section>
            ${annexureHtml ? `
            <section class="sat-slip-section">
                <div class="sat-slip-section-head"><span><b>2</b> ANNEXURE A</span></div>
                <div class="sat-slip-section-content">
                    <h2>Location Wise Sum Insured Bifurcation</h2>
                    <div class="sat-slip-table-wrap">${annexureHtml}</div>
                </div>
            </section>` : ''}
        `;
    }

    function printSlip() {
        if (!slip) return;
        $('satPrintRoot').innerHTML = buildPrintDocument();
        window.print();
    }

    // ═══════════════════════════════════════════════════════════════════
    // DATA / REQUESTS
    // ═══════════════════════════════════════════════════════════════════

    async function request(url, options = {}) {
        const token = getJwtToken();
        if (!token) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your login token is missing or expired. Please log in again.');
        }
        const response = await fetch(url, {
            ...options,
            headers: {
                'X-Login-Id': loginId,
                ...(options.headers || {}),
                'Authorization': `Bearer ${token}`
            }
        });
        if (!response.ok) {
            const body = await response.json().catch(() => null);
            throw new Error(body?.message || body?.title || `Request failed (${response.status}).`);
        }
        return response.json();
    }

    function selectedClauseNames(quote) {
        const csv = quote.clausesRequired ?? quote.ClausesRequired ?? '';
        const ids = new Set(csv.split(',').map(id => id.trim()).filter(Boolean));
        return allClauses
            .filter(clause => ids.has(String(clause.clauseId ?? clause.ClauseId)))
            .map(clause => clause.clauseName ?? clause.ClauseName);
    }

    // ═══════════════════════════════════════════════════════════════════
    // RENDERING — shared builders used by both the live page and print
    // ═══════════════════════════════════════════════════════════════════

    function getRfqRowPairs(quote) {
        const quoteNumberRaw = quote.quoteNumber ?? quote.QuoteNumber ?? '';
        const quoteNumber = String(quoteNumberRaw).trim();

        const rows = [];
        rows.push(['Quote Number', escapeHtml(quoteNumber) || '<span class="sat-slip-empty">—</span>']);
        rows.push(['Name of Insured', escapeHtml(quote.insuredName ?? quote.InsuredName ?? '')]);
        rows.push(['Address of Insured', escapeHtml(quote.insuredAddress ?? quote.InsuredAddress ?? '').replace(/\r?\n/g, '<br>')]);
        rows.push(['Insurance Company', escapeHtml(quote.insuranceCompanyName ?? quote.InsuranceCompanyName ?? '')]);
        rows.push(['Period of Insurance', formatDateRange(quote)]);
        rows.push(['Risk Location', escapeHtml(quote.riskLocation ?? quote.RiskLocation ?? '') || 'Various as per Annexure']);
        rows.push(['Occupancy', escapeHtml(quote.occupancy ?? quote.Occupancy ?? '') || 'Various as per Annexure']);
        rows.push(['Interest', escapeHtml(quote.interest ?? quote.Interest ?? '')]);
        rows.push(['Sum Insured (Rs.)', formatAmount(quote.sumInsured ?? quote.SumInsured)]);
        rows.push(['Loss Limit', escapeHtml(quote.lossLimit ?? quote.LossLimit ?? '')]);
        rows.push(['Deductible(s)', escapeHtml(quote.deductibles ?? quote.Deductibles ?? '')]);
        rows.push(['Claim History', escapeHtml(quote.claimHistory ?? quote.ClaimHistory ?? '') || 'NIL']);
        rows.push(['Clauses Required', slip.clauses.length ? renderList(slip.clauses) : '']);
        rows.push(['Notes', escapeHtml(quote.notes ?? quote.Notes ?? '').replace(/\r?\n/g, '<br>')]);
        rows.push(['Premium (bef. GST) (Rs.)', formatAmount(quote.premiumBeforeGst ?? quote.PremiumBeforeGst)]);
        rows.push(['GST (Rs.)', formatAmount(quote.gstAmount ?? quote.GstAmount)]);
        rows.push(['Premium (incl. GST) (Rs.)', formatAmount(quote.premiumWithGst ?? quote.PremiumWithGst)]);
        return rows;
    }

    function renderSlip() {
        const quote = slip.quote;
        const entityName = quote.entityName ?? quote.EntityName ?? '';
        const title = `RFQ FOR RENEWAL OF ${(entityName || 'STAND-ALONE TERRORISM POLICY').toUpperCase()}`;
        $('slipTitle').textContent = title;

        const rows = getRfqRowPairs(quote);
        $('rfqSection').hidden = false;
        $('rfqContent').innerHTML = rows.map((row, index) => rfqRow(index + 1, row[0], row[1])).join('');

        const locations = quote.annexureRows ?? quote.AnnexureRows ?? [];
        $('annexSection').hidden = locations.length === 0;
        if (locations.length) {
            $('annexureContent').innerHTML = buildAnnexureTableHtml(locations);
        }
    }

    function buildAnnexureTableHtml(locations) {
        const headers = ['S.No', 'Insured', 'Location', 'Village/City', 'State', 'MD (Rs.)', 'BI (Rs.)', 'Total (Rs.)'];
        const ordered = [...locations].sort((a, b) =>
            Number(a.serialNo ?? a.SerialNo) - Number(b.serialNo ?? b.SerialNo));
        let totalMd = 0;
        let totalBi = 0;
        const rows = ordered.map(location => {
            const md = Number(location.materialDamage ?? location.MaterialDamage ?? 0);
            const bi = Number(location.businessInterruption ?? location.BusinessInterruption ?? 0);
            totalMd += md;
            totalBi += bi;
            return `<tr>
                <td class="num">${location.serialNo ?? location.SerialNo}</td>
                <td class="left">${escapeHtml(location.insuredName ?? location.InsuredName ?? '')}</td>
                <td class="left">${escapeHtml(location.locationAddress ?? location.LocationAddress ?? '').replace(/\r?\n/g, '<br>')}</td>
                <td>${escapeHtml(location.villageCity ?? location.VillageCity ?? '')}</td>
                <td>${escapeHtml(location.state ?? location.State ?? '')}</td>
                <td class="num">${formatAmount(md, 0)}</td>
                <td class="num">${formatAmount(bi, 0)}</td>
                <td class="num">${formatAmount(md + bi, 0)}</td>
            </tr>`;
        });
        return `<table class="sat-slip-table sat-annexure-table">
            <colgroup>
                <col style="width:5%"><col style="width:16%"><col style="width:20%">
                <col style="width:11%"><col style="width:9%"><col style="width:12%">
                <col style="width:12%"><col style="width:15%">
            </colgroup>
            <thead><tr>${headers.map(header => `<th>${escapeHtml(header)}</th>`).join('')}</tr></thead>
            <tbody>${rows.join('')}</tbody>
            <tfoot><tr>
                <td class="left" colspan="5">TOTAL</td>
                <td class="num">${formatAmount(totalMd, 0)}</td>
                <td class="num">${formatAmount(totalBi, 0)}</td>
                <td class="num">${formatAmount(totalMd + totalBi, 0)}</td>
            </tr></tfoot>
            </table>`;
    }

    function rfqRow(number, label, value) {
        return `<div class="sat-slip-rfq-row"><span class="sat-slip-rfq-number">${number}</span>
            <strong>${escapeHtml(label)}</strong><span>${value}</span></div>`;
    }

    function renderList(items) {
        return `<ul class="sat-slip-list">${items.map(item => `<li>${escapeHtml(item)}</li>`).join('')}</ul>`;
    }

    function formatDateRange(quote) {
        const start = quote.periodFrom ?? quote.PeriodFrom;
        const end = quote.periodTo ?? quote.PeriodTo;
        if (!start || !end) return '';
        return `${formatDate(start)} to ${formatDate(end)}`;
    }

    function formatDate(value) {
        const [year, month, day] = String(value).slice(0, 10).split('-').map(Number);
        return new Date(Date.UTC(year, month - 1, day)).toLocaleDateString('en-GB', {
            day: '2-digit', month: 'short', year: 'numeric', timeZone: 'UTC'
        }).replace(/ /g, '-');
    }

    function formatAmount(value, decimals = 0) {
        const amount = Number(value);
        return Number.isFinite(amount)
            ? new Intl.NumberFormat('en-IN', { minimumFractionDigits: decimals, maximumFractionDigits: decimals }).format(amount)
            : '';
    }

    function showMessage(text, success, title = 'Unable to load slip', targetId = 'slipMessage') {
        const message = $(targetId);
        if (!text) {
            message.hidden = true;
            message.textContent = '';
            return;
        }
        message.textContent = text;
        message.className = `sat-message ${success ? 'success' : 'error'}`;
        message.hidden = false;
        if (!success && targetId === 'slipMessage' && window.Swal)
            window.Swal.fire({ icon: 'error', title, text });
    }

    function escapeHtml(value) {
        return String(value ?? '').replace(/[&<>"']/g, character => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
        })[character]);
    }
})(); 