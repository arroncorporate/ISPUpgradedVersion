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
    // Tracks recipients selected from a named group so To recipients remain group-private.
    const selectedRecipientGroups = new Map();

    // Attachment state for direct Microsoft Graph email sending.
    let attachmentState = { excel: true, pdf: true };
    // User-selected supporting documents for the SAT email.
    let uploadedDocuments = [];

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
        ensureConnectMicrosoft365Button();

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
        bindInsurerDialog();
        $('addToCompareButton').addEventListener('click', openComparison);
        $('closeEmail').addEventListener('click', closeEmailDialog);
        $('cancelEmail').addEventListener('click', closeEmailDialog);
        ['mailTo', 'mailCc'].forEach(id => {
            $(id).addEventListener('input', searchEmailRecipients);
        });
        $('emailForm').addEventListener('submit', sendEmail);
        $('mailAttachments').addEventListener('click', onAttachmentRemoveClick);
        ensureDocumentUploadUi();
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


    // Connect Microsoft 365 using delegated Graph Mail.Send permission.
    function ensureConnectMicrosoft365Button() {
        const button = $('connectMicrosoft365Button');
        if (!button || button.dataset.microsoft365Bound === 'true') return;
        button.addEventListener('click', async () => {
            const originalText = button.textContent;
            button.disabled = true;
            button.textContent = 'Connecting...';
            showEmailError('');
            try {
                const { account } = await connectMicrosoft365();
                button.textContent = 'Microsoft 365 Connected';
                button.title = account.username || account.name || 'Microsoft 365 connected';
                if (window.Swal) await window.Swal.fire({
                    icon: 'success', title: 'Microsoft 365 Connected',
                    text: 'You can now send SAT emails directly from your connected Microsoft 365 mailbox.',
                    confirmButtonColor: '#0739b8'
                });
            } catch (error) {
                console.error('SAT Microsoft 365 connection error:', error);
                button.textContent = originalText;
                showEmailError(error.message || 'Unable to connect Microsoft 365.');
            } finally {
                button.disabled = false;
            }
        });
        button.dataset.microsoft365Bound = 'true';
    }

    async function getSatMsalInstance() {
        let instance = window.msalInstance || null;
        if (window.msalReady) {
            try {
                const ready = await window.msalReady;
                if (ready && typeof ready.getAllAccounts === 'function') instance = ready;
            } catch (error) {
                console.error('Existing MSAL initialization failed:', error);
            }
        }
        if (instance && typeof instance.getAllAccounts === 'function') return instance;

        const loadScriptOnce = src => new Promise((resolve, reject) => {
            const script = document.createElement('script');
            script.src = src;
            script.async = true;
            script.onload = resolve;
            script.onerror = () => reject(new Error('Could not load script: ' + src));
            document.head.appendChild(script);
        });
        if (!window.msal) {
            await loadScriptOnce('https://cdn.jsdelivr.net/npm/@azure/msal-browser@4.25.0/lib/msal-browser.min.js');
        }
        if (!window.msal) throw new Error('MSAL Browser library did not load. Check the MSAL CDN request.');
        if (!window.msalReady && !window.msalInstance) {
            await loadScriptOnce('/js/msal-config.js?v=20261019-1');
        }
        if (window.msalReady) instance = await window.msalReady;
        else instance = window.msalInstance || null;
        if (!instance || typeof instance.getAllAccounts !== 'function') {
            throw new Error('MSAL is not initialized. Check /js/msal-config.js and Azure Entra configuration.');
        }
        window.msalInstance = instance;
        return instance;
    }

    const graphScopes = ['User.Read', 'Mail.Send'];
    async function connectMicrosoft365() {
        const msal = await getSatMsalInstance();
        let account = msal.getActiveAccount() || msal.getAllAccounts()[0];
        if (!account) {
            const result = await msal.loginPopup({ scopes: graphScopes });
            account = result.account;
        }
        if (!account) throw new Error('Microsoft 365 sign-in was not completed.');
        msal.setActiveAccount(account);
        let tokenResult;
        try {
            tokenResult = await msal.acquireTokenSilent({ account, scopes: graphScopes });
        } catch (_) {
            tokenResult = await msal.acquireTokenPopup({ account, scopes: graphScopes });
        }
        if (!tokenResult?.accessToken) throw new Error('Unable to obtain Microsoft Graph access token.');
        return { msal, account, accessToken: tokenResult.accessToken };
    }

    async function getMicrosoft365AccessToken() {
        const msal = await getSatMsalInstance();
        const account = msal.getActiveAccount() || msal.getAllAccounts()[0];
        if (!account) {
            throw new Error('Microsoft 365 is not connected. Click Connect Microsoft 365 once, then try Send Mail again.');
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

    // ═══════════════════════════════════════════════════════════════════
    // EMAIL DIALOG
    // ═══════════════════════════════════════════════════════════════════

    // Adds a scoped Browse & Upload control without changing the existing HTML.
    function ensureDocumentUploadUi() {
        const container = $('mailAttachments');
        if (!container || $('satUploadDocuments')) return;

        const uploadSection = document.createElement('div');
        uploadSection.id = 'satUploadDocuments';
        uploadSection.className = 'sat-upload-documents';
        uploadSection.innerHTML = `
            <div class="sat-upload-documents-actions">
                <button type="button" class="sat-upload-browse-button" id="satBrowseDocuments">＋ Browse &amp; Upload Document</button>
                <input type="file" id="satDocumentPicker" multiple hidden
                    accept=".pdf,.doc,.docx,.xls,.xlsx,.csv,.txt,.jpg,.jpeg,.png" />
            </div>
            <div id="satUploadedDocumentList" class="sat-uploaded-document-list" aria-live="polite"></div>
        `;
        const emptyPlaceholder = $('mailAttachmentsEmpty');
        container.insertBefore(uploadSection, emptyPlaceholder || null);

        const style = document.createElement('style');
        style.id = 'satUploadDocumentsStyles';
        style.textContent = `
            .sat-upload-documents{width:100%;margin-top:12px;padding:12px;border:1px dashed #b8c8df;border-radius:10px;background:#f8fbff}
            .sat-upload-documents-actions{display:flex;justify-content:center;align-items:center}
            .sat-upload-browse-button{border:1px solid #0b4ca3;border-radius:7px;background:#fff;color:#0b4ca3;padding:9px 16px;font:inherit;font-weight:600;cursor:pointer}
            .sat-upload-browse-button:hover{background:#edf5ff}
            .sat-uploaded-document-list{display:flex;flex-direction:column;gap:7px;margin-top:9px}
            .sat-uploaded-document-row{display:flex;align-items:center;justify-content:space-between;gap:10px;padding:8px 10px;background:#fff;border:1px solid #e0e8f2;border-radius:7px;min-width:0}
            .sat-uploaded-document-name{overflow:hidden;text-overflow:ellipsis;white-space:nowrap;font-size:13px;color:#24364b}
            .sat-uploaded-document-remove{flex:0 0 auto;border:0;background:transparent;color:#c62828;font-size:19px;line-height:1;cursor:pointer;padding:2px 6px}
        `;
        document.head.appendChild(style);

        $('satBrowseDocuments').addEventListener('click', () => $('satDocumentPicker').click());
        $('satDocumentPicker').addEventListener('change', event => {
            const selected = Array.from(event.target.files || []);
            const existingKeys = new Set(uploadedDocuments.map(file => `${file.name}:${file.size}:${file.lastModified}`));
            selected.forEach(file => {
                const key = `${file.name}:${file.size}:${file.lastModified}`;
                if (!existingKeys.has(key)) {
                    uploadedDocuments.push(file);
                    existingKeys.add(key);
                }
            });
            event.target.value = '';
            renderUploadedDocuments();
            showEmailError('');
        });
    }

    function renderUploadedDocuments() {
        const list = $('satUploadedDocumentList');
        if (!list) return;
        list.replaceChildren();
        uploadedDocuments.forEach((file, index) => {
            const row = document.createElement('div');
            row.className = 'sat-uploaded-document-row';
            const name = document.createElement('span');
            name.className = 'sat-uploaded-document-name';
            name.textContent = `📎 ${file.name}`;
            name.title = file.name;
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.className = 'sat-uploaded-document-remove';
            remove.dataset.uploadedDocumentIndex = String(index);
            remove.setAttribute('aria-label', `Remove ${file.name}`);
            remove.title = 'Remove document';
            remove.textContent = '×';
            row.append(name, remove);
            list.appendChild(row);
        });
    }

    function openEmailDialog() {
        $('mailError').hidden = true;
        $('mailError').textContent = '';

        attachmentState = { excel: true, pdf: true };
        uploadedDocuments = [];
        renderUploadedDocuments();
        $('attachExcelName').textContent = `SAT_GenerateSlip_${quotationId}.xlsx`;
        $('attachPdfName').textContent = `SAT_GenerateSlip_${quotationId}.pdf`;
        $('attachExcelRow').hidden = false;
        $('attachPdfRow').hidden = false;
        $('mailAttachmentsEmpty').hidden = true;

        $('mailOverlay').hidden = false;
        $('mailTo').focus();
    }

    function onAttachmentRemoveClick(event) {
        const uploadedRemove = event.target.closest('.sat-uploaded-document-remove');
        if (uploadedRemove) {
            const index = Number(uploadedRemove.dataset.uploadedDocumentIndex);
            if (Number.isInteger(index) && index >= 0 && index < uploadedDocuments.length) {
                uploadedDocuments.splice(index, 1);
                renderUploadedDocuments();
            }
            showEmailError('');
            return;
        }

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
                () => addSelectedRecipients(input, [...group.addresses.values()], group.name));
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
                () => addSelectedRecipients(input, [recipient.emailAddress], null));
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

    function addSelectedRecipients(input, addresses, groupName = null) {
        const value = input.value;
        const separatorIndex = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
        const precedingRecipients = separatorIndex < 0
            ? []
            : value.slice(0, separatorIndex).split(/[;,]/).map(address => address.trim()).filter(Boolean);
        const recipients = new Map();
        [...precedingRecipients, ...addresses].forEach(address => {
            const normalized = address.trim();
            if (normalized) {
                const key = normalized.toLocaleLowerCase();
                recipients.set(key, normalized);
                if (input.id === 'mailTo' && addresses.some(item => item.trim().toLocaleLowerCase() === key)) {
                    if (groupName) selectedRecipientGroups.set(key, groupName);
                    else selectedRecipientGroups.delete(key);
                }
            }
        });
        input.value = recipients.size ? `${[...recipients.values()].join('; ')}; ` : '';
        $(`${input.id}Suggestions`).hidden = true;
        input.setAttribute('aria-expanded', 'false');
        input.focus();
    }

    // Direct Microsoft Graph email sending. Does not open Outlook compose.
    async function sendEmail(event) {
        event.preventDefault();
        const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
        const cc = $('mailCc').value.trim().replace(/[;,]\s*$/, '');
        const subject = $('mailSubject').value.trim();
        const message = $('mailMessage').value;
        const normalizeEmails = value => (value || '').split(/[;,]/).map(email => email.trim()).filter(Boolean);
        const toEmails = normalizeEmails(to);
        const ccEmails = normalizeEmails(cc);

        if (!toEmails.length) { showEmailError('Enter at least one recipient or select a group.'); $('mailTo').focus(); return; }
        const validEmail = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
        if (![...toEmails, ...ccEmails].every(email => validEmail.test(email))) {
            showEmailError('Please enter valid email addresses in To and CC.'); return;
        }
        const toSet = new Set(toEmails.map(email => email.toLowerCase()));
        const duplicateCc = [...new Set(ccEmails.filter(email => toSet.has(email.toLowerCase())))];
        if (duplicateCc.length) {
            showEmailError('These email addresses are already present in To. Please remove them from CC: ' + duplicateCc.join(', '));
            $('mailCc').focus(); return;
        }
        if (!subject) { showEmailError('Subject is required.'); $('mailSubject').focus(); return; }
        if (!attachmentState.excel && !attachmentState.pdf && !uploadedDocuments.length) { showEmailError('Select at least one attachment to send.'); return; }

        const button = $('sendEmail');
        button.disabled = true;
        button.textContent = 'Sending Email...';
        showEmailError('');
        try {
            if (!loginId || !getJwtToken()) throw new Error('Your portal login has expired. Please log in again.');
            const accessToken = await getMicrosoft365AccessToken();

            async function getSlipFile(format) {
                const response = await fetch(`/api/sat/slips/${quotationId}/export?format=${encodeURIComponent(format)}`, {
                    headers: { 'X-Login-Id': loginId, Authorization: `Bearer ${getJwtToken()}` },
                    cache: 'no-store'
                });
                if (!response.ok) {
                    const body = await response.json().catch(() => null);
                    throw new Error(body?.message || body?.title || `${format.toUpperCase()} export failed (${response.status}).`);
                }
                const blob = await response.blob();
                if (!blob.size) throw new Error(`${format.toUpperCase()} export returned an empty file.`);
                return {
                    name: getExportFileName(response, format),
                    contentType: format === 'xlsx' ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' : 'application/pdf',
                    blob
                };
            }
            const blobToBase64 = blob => new Promise((resolve, reject) => {
                const reader = new FileReader();
                reader.onload = () => { const result = reader.result; resolve(result.substring(result.indexOf(',') + 1)); };
                reader.onerror = () => reject(new Error('Unable to read attachment.'));
                reader.readAsDataURL(blob);
            });

            const files = [];
            if (attachmentState.excel) files.push(await getSlipFile('xlsx'));
            if (attachmentState.pdf) files.push(await getSlipFile('pdf'));
            uploadedDocuments.forEach(file => files.push({
                name: file.name,
                contentType: file.type || 'application/octet-stream',
                blob: file
            }));
            const totalBytes = files.reduce((total, file) => total + file.blob.size, 0);
            if (totalBytes > 2.5 * 1024 * 1024) {
                throw new Error('Combined attachments exceed 2.5 MB. Select one attachment or reduce the file size.');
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
            // Group recipients receive only their own group's message. Manually
            // entered or individually selected To recipients each receive a separate message.
            const emailGroups = new Map();
            toEmails.forEach(address => {
                const key = address.toLocaleLowerCase();
                const groupName = selectedRecipientGroups.get(key);
                const groupKey = groupName ? `group:${groupName.toLocaleLowerCase()}` : `individual:${key}`;
                if (!emailGroups.has(groupKey)) emailGroups.set(groupKey, { name: groupName, emails: [] });
                if (!emailGroups.get(groupKey).emails.some(item => item.toLocaleLowerCase() === key))
                    emailGroups.get(groupKey).emails.push(address);
            });

            async function sendGraphMail(toAddresses, ccAddresses, mailSubject, mailBody) {
                const graphMessage = {
                    message: {
                        subject: mailSubject,
                        body: { contentType: 'Text', content: mailBody.replace(/\\r\\n/g, '\\n').replace(/\\r/g, '\\n').trim() },
                        toRecipients: toAddresses.map(address => ({ emailAddress: { address } })),
                        ccRecipients: ccAddresses.map(address => ({ emailAddress: { address } })),
                        attachments
                    },
                    saveToSentItems: true
                };
                const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: { Authorization: `Bearer ${accessToken}`, 'Content-Type': 'application/json' },
                    body: JSON.stringify(graphMessage)
                });
                if (!response.ok) {
                    const detail = (await response.text()).substring(0, 500);
                    throw new Error(`Microsoft 365 email sending failed (${response.status}): ${detail}`);
                }
            }

            for (const group of emailGroups.values()) {
                await sendGraphMail(group.emails, ccEmails, subject, message);
            }

            // Separate CC summary: CC recipients can see every To address without
            // exposing one To group to another or adding To recipients to the summary.
            if (ccEmails.length) {
                const summaryBody = `${message.trim()}\\n\\nTo Recipients Summary:\\n${toEmails.join('\\n')}`;
                await sendGraphMail(ccEmails, [], `${subject} — To Recipients Summary`, summaryBody);
            }
            closeEmailDialog();
            selectedRecipientGroups.clear();
            if (window.Swal) {
                await window.Swal.fire({ icon: 'success', title: 'Mail Sent!', text: `SAT email sent in ${emailGroups.size} group/individual message(s). CC recipients also received a separate To-recipients summary.`, confirmButtonColor: '#0739b8' });
            } else {
                alert('SAT quotation email sent successfully.');
            }
        } catch (error) {
            console.error('SAT direct email error:', error);
            showEmailError(error.message || 'Unable to send email.');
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

    // =====================================================================
    //  Add To Compare  - insurer responses side by side (SAT/add-to-compare.html)
    // =====================================================================
    function openComparison() {
        window.location.assign(
            `/SAT/add-to-compare.html?quoteId=${encodeURIComponent(quotationId)}` +
            `&quotationId=${encodeURIComponent(quotationId)}&info=${encodeURIComponent(infoParam)}`);
    }

    // =====================================================================
    //  Send to Insurance Company
    //  1. pick insurance company + recipients   (GET /api/insurance-company-rfq/companies, .../{id}/recipients)
    //  2. mail the Excel + PDF slip from the user's Microsoft 365 mailbox (Microsoft Graph)
    //  3. record the RFQ assignment so it shows in the insurer portal    (POST /api/insurance-company-rfq/assign, productCode SAT)
    // =====================================================================
    function pickValue(obj, ...names) {
        if (!obj || typeof obj !== 'object') return '';
        for (const name of names) {
            const key = Object.keys(obj).find(k => k.toLowerCase() === String(name).toLowerCase());
            if (key && obj[key] !== null && obj[key] !== undefined) return obj[key];
        }
        return '';
    }

    function asList(result) {
        if (Array.isArray(result)) return result;
        if (!result) return [];
        return result.data || result.items || result.companies || result.recipients || [];
    }

    function blobToBase64(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => { const result = reader.result; resolve(result.substring(result.indexOf(',') + 1)); };
            reader.onerror = () => reject(new Error('Unable to read attachment.'));
            reader.readAsDataURL(blob);
        });
    }

    async function fetchSlipFile(format) {
        const response = await fetch(`/api/sat/slips/${quotationId}/export?format=${encodeURIComponent(format)}`, {
            headers: { 'X-Login-Id': loginId, Authorization: `Bearer ${getJwtToken()}` },
            cache: 'no-store'
        });
        if (!response.ok) {
            const body = await response.json().catch(() => null);
            throw new Error(body?.message || body?.title || `${format.toUpperCase()} export failed (${response.status}).`);
        }
        const blob = await response.blob();
        if (!blob.size) throw new Error(`${format.toUpperCase()} export returned an empty file.`);
        return {
            name: getExportFileName(response, format),
            contentType: format === 'xlsx'
                ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                : 'application/pdf',
            blob
        };
    }

    // Uses the connected Microsoft 365 account; signs in (popup) when it is not connected yet.
    async function getMailTokenWithSignIn() {
        try {
            return await getMicrosoft365AccessToken();
        } catch (silentError) {
            const { accessToken } = await connectMicrosoft365();
            return accessToken;
        }
    }

    function bindInsurerDialog() {
        const overlay = $('insurerOverlay');
        const select = $('insurerSelect');
        const box = $('insurerRecipients');
        const status = $('insurerMessage');
        const sendButton = $('sendInsurerRfq');
        if (!overlay || !select || !box || !sendButton) return;

        let companiesLoaded = false;
        const setStatus = text => { status.textContent = text || ''; };

        function openDialog() {
            loadCompanies();
            overlay.hidden = false;
        }

        function closeDialog() {
            overlay.hidden = true;
        }

        async function loadCompanies() {
            if (companiesLoaded) return;
            select.innerHTML = '<option value="">Loading insurance companies...</option>';
            try {
                const companies = asList(await request('/api/insurance-company-rfq/companies'));
                select.innerHTML = '<option value="">Select Insurance Company</option>';
                companies.forEach(company => {
                    const id = pickValue(company, 'companyId');
                    const name = pickValue(company, 'companyName');
                    if (id === '' || !name) return;
                    const option = document.createElement('option');
                    option.value = String(id);
                    option.textContent = String(name);
                    select.appendChild(option);
                });
                if (select.options.length === 1) select.options[0].textContent = 'No insurance companies found.';
                companiesLoaded = true;
            } catch (error) {
                console.error('SAT insurance company loading error:', error);
                select.innerHTML = '<option value="">Unable to load insurance companies</option>';
                setStatus(error.message);
            }
        }

        async function loadRecipients() {
            const companyId = select.value;
            box.textContent = '';
            setStatus('');
            if (!companyId) { box.textContent = 'Select an insurance company first.'; return; }
            box.textContent = 'Loading recipients...';
            try {
                const recipients = asList(await request(
                    `/api/insurance-company-rfq/companies/${encodeURIComponent(companyId)}/recipients`));
                box.replaceChildren();
                if (!recipients.length) { box.textContent = 'No active recipients found for this company.'; return; }
                recipients.forEach(recipient => {
                    const recipientLoginId = pickValue(recipient, 'loginId');
                    if (recipientLoginId === '' || recipientLoginId == null) return;
                    const email = pickValue(recipient, 'email', 'loginEmail');
                    const userName = pickValue(recipient, 'userName', 'loginName');

                    const label = document.createElement('label');
                    const checkbox = document.createElement('input');
                    checkbox.type = 'checkbox';
                    checkbox.className = 'sat-insurer-recipient';
                    checkbox.value = String(recipientLoginId);
                    checkbox.dataset.email = String(email || '');
                    checkbox.dataset.loginPassword = String(pickValue(recipient, 'loginPassword') || '');
                    checkbox.dataset.portalUrl = String(pickValue(recipient, 'portalUrl') || '');
                    checkbox.dataset.loginName = String(userName || '');
                    const text = document.createElement('span');
                    text.textContent = `${userName || recipientLoginId} (${email || 'No email'})`;
                    label.append(checkbox, text);
                    box.appendChild(label);
                });
                if (!box.children.length) box.textContent = 'No valid recipient records found.';
            } catch (error) {
                console.error('SAT recipient loading error:', error);
                box.textContent = 'Unable to load recipients.';
                setStatus(error.message);
            }
        }

        async function sendRfq() {
            const companyId = Number(select.value || 0);
            const selected = Array.from(box.querySelectorAll('.sat-insurer-recipient:checked'));
            const recipientLoginIds = selected.map(cb => Number(cb.value));
            const emails = selected.map(cb => String(cb.dataset.email || '').trim());

            if (!companyId) { setStatus('Please select an insurance company.'); return; }
            if (!selected.length || emails.some(email => !email)) {
                setStatus('Please select valid recipients with email addresses.');
                return;
            }
            if (!Number.isInteger(quotationId) || quotationId <= 0) { setStatus('Quotation ID is missing.'); return; }
            if (!loginId || !getJwtToken()) { setStatus('Application session expired. Please login again.'); return; }

            sendButton.disabled = true;
            sendButton.textContent = 'Sending...';
            try {
                const accessToken = await getMailTokenWithSignIn();

                const files = [await fetchSlipFile('xlsx'), await fetchSlipFile('pdf')];
                const totalBytes = files.reduce((total, file) => total + file.blob.size, 0);
                if (totalBytes > 2.5 * 1024 * 1024) throw new Error('Excel and PDF attachments exceed 2.5 MB.');
                const attachments = [];
                for (const file of files) {
                    attachments.push({
                        '@odata.type': '#microsoft.graph.fileAttachment',
                        name: file.name,
                        contentType: file.contentType,
                        contentBytes: await blobToBase64(file.blob)
                    });
                }

                const quoteNumber = slip?.quote?.quoteNumber || String(quotationId);
                const portalUrl = selected[0].dataset.portalUrl || '';
                const names = selected.map(cb => cb.dataset.loginName).filter(Boolean);
                const passwords = selected.map(cb => cb.dataset.loginPassword).filter(Boolean);
                const body =
                    'Dear Insurance Company,\n\n' +
                    'Please find attached the SAT (Stand-Alone Terrorism) quotation slip for your review.\n\n' +
                    `Quote Number: ${quoteNumber}\n\n` +
                    `Insurance Company Portal: ${portalUrl || 'Please contact Arron Insurance Brokers for the portal link.'}\n` +
                    `Login ID(s): ${names.length ? names.join(', ') : 'Please contact Arron Insurance Brokers.'}\n` +
                    `Login Password(s): ${passwords.length ? passwords.join(', ') : 'Please contact Arron Insurance Brokers.'}\n\n` +
                    'Please log in to the portal to review the RFQ.\n\n' +
                    'Regards,\nAdani Insurance ';

                const graph = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: { Authorization: `Bearer ${accessToken}`, 'Content-Type': 'application/json' },
                    body: JSON.stringify({
                        message: {
                            subject: `SAT RFQ - ${quoteNumber}`,
                            body: { contentType: 'Text', content: body },
                            toRecipients: emails.map(address => ({ emailAddress: { address } })),
                            attachments
                        },
                        saveToSentItems: true
                    })
                });
                if (!graph.ok) {
                    const detail = await graph.text();
                    throw new Error(`Microsoft Graph sendMail failed (${graph.status}): ${detail.substring(0, 700)}`);
                }

                // SAT keys only off QuotationId, so QuoteId carries the same value.
                const assign = await fetch('/api/insurance-company-rfq/assign', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'X-Login-Id': loginId,
                        Authorization: `Bearer ${getJwtToken()}`
                    },
                    body: JSON.stringify({
                        quoteId: quotationId,
                        quotationId,
                        companyId,
                        productCode: 'SAT',
                        recipientLoginIds
                    })
                });
                const assignResult = await assign.json().catch(() => ({}));
                if (!assign.ok) {
                    throw new Error(`Email sent, but assignment saving failed: ${assignResult.message || assign.status}`);
                }

                const okText = 'SAT RFQ email sent and assignment saved successfully.';
                setStatus(okText);
                if (window.Swal) {
                    await Swal.fire({ icon: 'success', title: 'RFQ Sent Successfully', text: okText, confirmButtonColor: '#0739b8' });
                } else {
                    alert(okText);
                }
                closeDialog();
            } catch (error) {
                console.error('SAT Send RFQ error:', error);
                setStatus(error.message || 'Unable to send SAT RFQ.');
            } finally {
                sendButton.disabled = false;
                sendButton.textContent = 'Send RFQ';
            }
        }

        $('openInsuranceCompanyButton').addEventListener('click', openDialog);
        $('closeInsurer').addEventListener('click', closeDialog);
        $('cancelInsurer').addEventListener('click', closeDialog);
        overlay.addEventListener('click', event => { if (event.target === overlay) closeDialog(); });
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && !overlay.hidden) closeDialog();
        });
        select.addEventListener('change', loadRecipients);
        $('insurerSelectAll').addEventListener('click', () => {
            const boxes = box.querySelectorAll('.sat-insurer-recipient');
            const all = boxes.length > 0 && Array.from(boxes).every(cb => cb.checked);
            boxes.forEach(cb => { cb.checked = !all; });
        });
        sendButton.addEventListener('click', sendRfq);
    }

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

        const quoteNumber = String(
            quote.quoteNumber ?? quote.QuoteNumber ?? ''
        ).trim();

        const baseMailSubject = 'Request for Quotation - SAT' +
            (quoteNumber ? ` - Quote No: ${quoteNumber}` : '');

        $('mailSubject').value = baseMailSubject;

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