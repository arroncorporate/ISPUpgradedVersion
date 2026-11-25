(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
    const params = new URLSearchParams(window.location.search);
    const quoteId = Number(params.get('quoteId'));
    const quotationId = Number(params.get('quotationId'));
    const slipGeneratedKey = `cgl-slip-generated:${quoteId}:${quotationId}`;
    let slip;
    const emailSearchStates = new Map();
    const emailRecipientCache = new Map();
    // Tracks recipients selected through a group suggestion; manual/individual recipients are sent separately.
    const selectedRecipientGroups = new Map();
    let cglUploadedDocuments = [];

    document.addEventListener('DOMContentLoaded', initialize);

    async function initialize() {
        if (!loginId) {
            window.location.replace('/AdminLogin.html');
            return;
        }
        if (!Number.isInteger(quoteId) || quoteId <= 0 ||
            !Number.isInteger(quotationId) || quotationId <= 0) {
            showMessage('A valid quote and quotation reference is required.', false);
            return;
        }

        $('welcomeUser').textContent =
            sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID') ||
            'Welcome';
        $('logoutBtn').addEventListener('click', () => {
            sessionStorage.clear();
            window.location.replace('/AdminLogin.html');
        });
        $('backToQuote').href =
            `/CGL/premium-calc.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&slipGenerated=${params.get('slipGenerated') === 'true'}`;
        bindActions();

        try {
            showMessage('Loading quotation slip...', true);
            const quote = await request(
                `/api/cgl/view-cgl-quotation/${quoteId}?quotationId=${quotationId}`);
            const [clauses, requirements] = await Promise.all([
                request('/api/cgl/lookups/clauses?type=Clause'),
                request('/api/cgl/lookups/clauses?type=SpecialRequirement')
            ]);
            slip = {
                quote,
                clauses: selectedItems(clauses, quote.clauseIds ?? quote.ClauseIds ?? []),
                requirements: selectedItems(
                    requirements,
                    quote.specialRequirementIds ?? quote.SpecialRequirementIds ?? [])
            };
            renderSlip();
            $('slipActions').hidden = false;
            const isAlreadyGenerated = params.get('slipGenerated') === 'true' ||
                isSlipGeneratedCached();
            if (!isAlreadyGenerated) {
                await request(`/api/cgl/slips/${quoteId}/mark-generated?quotationId=${quotationId}`, {
                    method: 'POST'
                });
            }
            cacheSlipGenerated();
            params.set('slipGenerated', 'true');
            window.history.replaceState(null, '', `${window.location.pathname}?${params}`);
            showMessage('', true);
        } catch (error) {
            showMessage(error.message, false);
        }
    }

    function isSlipGeneratedCached() {
        try {
            return localStorage.getItem(slipGeneratedKey) === 'true';
        } catch (error) {
            console.warn('Unable to read cached CGL slip status.', error);
            return false;
        }
    }

    function cacheSlipGenerated() {
        try {
            localStorage.setItem(slipGeneratedKey, 'true');
        } catch (error) {
            console.warn('Unable to cache CGL slip status.', error);
        }
    }

    function bindActions() {
        ensureInsuranceCompanyUi();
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
        ensureConnectMicrosoft365Button();
        ensureCglUploadUi();
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && !$('mailOverlay').hidden)
                closeEmailDialog();
        });
        document.querySelectorAll('.cgl-slip-section-head').forEach(button => {
            button.addEventListener('click', () => {
                const section = button.closest('.cgl-slip-section');
                const expanded = button.getAttribute('aria-expanded') === 'true';
                button.setAttribute('aria-expanded', String(!expanded));
                section.classList.toggle('collapsed', expanded);
                section.querySelector('.cgl-slip-section-content').hidden = expanded;
                section.querySelector('.section-arrow').textContent = expanded ? '⌄' : '⌃';
            });
        });
    }

    function ensureConnectMicrosoft365Button() {
        const footer = document.querySelector('.cgl-mail-footer') ||
            $('sendEmail')?.parentElement;
        const sendButton = $('sendEmail');
        if (!footer || !sendButton) return;

        let button = $('connectMicrosoft365Button');
        if (!button) {
            button = document.createElement('button');
            button.type = 'button';
            button.id = 'connectMicrosoft365Button';
            button.className = 'sat-btn btn-save';
            button.textContent = 'Connect Microsoft 365';
            footer.insertBefore(button, sendButton);
        }
        if (button.dataset.microsoft365Bound !== 'true') {
            button.addEventListener('click', connectCglMicrosoft365);
            button.dataset.microsoft365Bound = 'true';
        }
    }


    // Add document upload controls without changing the existing HTML.
    function ensureCglUploadUi() {
        const attachmentName = $('mailAttachmentName');
        const attachmentRow = attachmentName?.closest('.cgl-mail-attachment');
        if (!attachmentRow || $('cglUploadDocuments')) return;

        const style = document.createElement('style');
        style.id = 'cglUploadDocumentsStyle';
        style.textContent = `
          .cgl-mail-attachment { display:flex; align-items:center; gap:10px; flex-wrap:wrap; }
          #cglUploadDocuments { flex:0 0 auto; min-width:112px; max-width:150px; padding:8px 12px;
            border:1px solid #2a6ab1; border-radius:6px; background:#fff; color:#2a6ab1;
            font:600 13px/1.25 Arial,sans-serif; cursor:pointer; white-space:normal; }
          #cglUploadDocuments:hover { background:#f1f7ff; }
          #cglUploadDocuments:focus-visible { outline:2px solid #2a6ab1; outline-offset:2px; }
          #cglUploadDocumentNames { flex:1 1 100%; min-width:0; display:flex; flex-direction:column; gap:5px; }
          .cgl-uploaded-file { display:flex; align-items:center; justify-content:space-between; gap:8px;
            padding:5px 8px; border:1px solid #d9e2ef; border-radius:4px; background:#f7faff;
            color:#334155; font:12px/1.35 Arial,sans-serif; }
          .cgl-uploaded-file span { overflow-wrap:anywhere; }
          .cgl-uploaded-file button { border:0; background:transparent; color:#b42318; cursor:pointer;
            font-size:16px; font-weight:bold; padding:0 4px; flex:0 0 auto; }
          @media (max-width:600px) {
            .cgl-mail-attachment { align-items:stretch; }
            #cglUploadDocuments { max-width:none; }
          }`;
        document.head.appendChild(style);

        const uploadButton = document.createElement('button');
        uploadButton.type = 'button';
        uploadButton.id = 'cglUploadDocuments';
        uploadButton.textContent = '+ Browse & Upload';
        uploadButton.setAttribute('aria-label', 'Browse and upload documents');

        const fileInput = document.createElement('input');
        fileInput.type = 'file';
        fileInput.id = 'cglUploadDocumentsInput';
        fileInput.multiple = true;
        fileInput.accept = '.pdf,.doc,.docx,.xls,.xlsx,.csv,.txt,.jpg,.jpeg,.png';
        fileInput.hidden = true;

        const names = document.createElement('div');
        names.id = 'cglUploadDocumentNames';
        names.setAttribute('aria-live', 'polite');

        // Place button beside the existing Excel + PDF attachment label.
        attachmentRow.appendChild(uploadButton);
        attachmentRow.appendChild(fileInput);
        attachmentRow.appendChild(names);

        uploadButton.addEventListener('click', () => fileInput.click());
        fileInput.addEventListener('change', () => {
            const accepted = Array.from(fileInput.files || []);
            accepted.forEach(file => {
                const key = `${file.name}:${file.size}:${file.lastModified}`;
                if (!cglUploadedDocuments.some(item => item.key === key))
                    cglUploadedDocuments.push({ key, file });
            });
            fileInput.value = '';
            renderCglUploadedDocuments();
        });
    }

    function renderCglUploadedDocuments() {
        const names = $('cglUploadDocumentNames');
        if (!names) return;
        names.replaceChildren();
        cglUploadedDocuments.forEach(item => {
            const row = document.createElement('div');
            row.className = 'cgl-uploaded-file';
            const label = document.createElement('span');
            label.textContent = item.file.name;
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.textContent = '×';
            remove.setAttribute('aria-label', `Remove ${item.file.name}`);
            remove.addEventListener('click', () => {
                cglUploadedDocuments = cglUploadedDocuments.filter(file => file.key !== item.key);
                renderCglUploadedDocuments();
            });
            row.append(label, remove);
            names.appendChild(row);
        });
    }

    async function connectCglMicrosoft365() {
        const button = $('connectMicrosoft365Button');
        if (!button) return;
        const originalText = button.textContent;
        button.disabled = true;
        button.textContent = 'Connecting...';
        showEmailError('');

        try {
            const msal = await resolveCglMsalInstance();
            let account = msal.getActiveAccount();
            if (!account) {
                const accounts = msal.getAllAccounts();
                account = accounts.length ? accounts[0] : null;
            }
            if (!account) {
                const result = await msal.loginPopup({
                    scopes: ['User.Read', 'Mail.Send']
                });
                account = result.account;
                if (account) msal.setActiveAccount(account);
            }
            if (!account) throw new Error('Microsoft 365 sign-in was not completed.');

            let tokenResult;
            try {
                tokenResult = await msal.acquireTokenSilent({
                    account,
                    scopes: ['User.Read', 'Mail.Send']
                });
            } catch (_) {
                tokenResult = await msal.acquireTokenPopup({
                    account,
                    scopes: ['User.Read', 'Mail.Send']
                });
            }
            if (!tokenResult?.accessToken)
                throw new Error('Unable to obtain Microsoft Graph access token.');

            button.textContent = 'Microsoft 365 Connected';
            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'success',
                    title: 'Microsoft 365 Connected',
                    text: 'You can now send CGL emails directly without opening Outlook.',
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                alert('Microsoft 365 connected successfully.');
            }
        } catch (error) {
            console.error('CGL Microsoft 365 connection error:', error);
            button.textContent = originalText;
            const message = error.message || 'Unable to connect Microsoft 365.';
            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'error',
                    title: 'Microsoft 365 Connection Failed',
                    text: message,
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                alert(message);
            }
        } finally {
            button.disabled = false;
        }
    }


    async function resolveCglMsalInstance() {
        let instance = window.msalInstance || null;

        if (window.msalReady) {
            try {
                const readyInstance = await Promise.race([
                    window.msalReady,
                    new Promise((_, reject) =>
                        setTimeout(
                            () => reject(new Error("MSAL initialization timed out.")),
                            10000
                        )
                    )
                ]);

                if (readyInstance &&
                    typeof readyInstance.getAllAccounts === "function") {
                    instance = readyInstance;
                }
            } catch (error) {
                console.error("Existing MSAL initialization failed:", error);
            }
        }

        if (instance && typeof instance.getAllAccounts === "function") {
            return instance;
        }

        throw new Error(
            "Microsoft authentication could not initialize. " +
            "Please check /js/msal-config.js and the browser Console."
        );
    }

    async function resolveCglMsalInstanceOld() {
        let instance = window.msalInstance || null;
        if (window.msalReady) {
            try {
                const readyInstance = await window.msalReady;
                if (readyInstance && typeof readyInstance.getAllAccounts === 'function')
                    instance = readyInstance;
            } catch (error) {
                console.error('Existing MSAL initialization failed:', error);
            }
        }
        if (instance && typeof instance.getAllAccounts === 'function') return instance;

        async function loadScriptOnce(src) {
            await new Promise((resolve, reject) => {
                const script = document.createElement('script');
                script.src = src;
                script.async = true;
                script.onload = resolve;
                script.onerror = () => reject(new Error('Could not load script: ' + src));
                document.head.appendChild(script);
            });
        }

        if (!window.msal)
            await loadScriptOnce('https://alcdn.msauth.net/browser/4.25.0/js/msal-browser.min.js');
        if (!window.msal)
            throw new Error('MSAL Browser library did not load. Check the MSAL CDN request.');

        window.msalReady = null;
        window.msalInstance = null;
        await loadScriptOnce('/js/msal-config.js?v=20261019-2');
        instance = window.msalReady
            ? await window.msalReady
            : (window.msalInstance || null);
        if (!instance || typeof instance.getAllAccounts !== 'function')
            throw new Error('MSAL config loaded but did not create an instance. Check /js/msal-config.js and browser Console.');
        window.msalInstance = instance;
        return instance;
    }


    function showEmailError(message) {
        const errorElement = $('mailError');

        if (!errorElement) {
            console.error('Mail error element #mailError not found:', message);
            return;
        }

        errorElement.textContent = message || '';
        errorElement.hidden = !message;
    }


    function openEmailDialog() {
        $('mailError').hidden = true;
        $('mailError').textContent = '';

        const quoteNumber = String(
            slip?.quote?.quoteNumber ??
            slip?.quote?.QuoteNumber ??
            quoteId ??
            ''
        ).trim();

        const baseMailSubject = 'Request for Quotation - CGL';

        $('mailSubject').value =
            quoteNumber &&
                !baseMailSubject.toLowerCase().includes(quoteNumber.toLowerCase())
                ? `${baseMailSubject} - Quote No: ${quoteNumber}`
                : baseMailSubject;

        $('mailAttachmentName').textContent =
            `CGL_GenerateSlip_${quoteId} — Excel + PDF`;

        $('mailOverlay').hidden = false;
        $('mailTo').focus();
    }

    function openEmailDialogOld() {
        $('mailError').hidden = true;
        $('mailError').textContent = '';
        // $('mailAttachmentName').textContent = `CGL_GenerateSlip_${quoteId}.xlsx`; hz
        $('mailAttachmentName').textContent =
            `CGL_GenerateSlip_${quoteId} — Excel + PDF`;
        $('mailOverlay').hidden = false;
        $('mailTo').focus();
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
                    `/api/cgl/email-recipients?searchTerm=${encodeURIComponent(searchTerm)}`,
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
        button.className = 'cgl-mail-suggestion';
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
        text.className = 'cgl-mail-suggestion';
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
            if (normalized)
                recipients.set(normalized.toLocaleLowerCase(), normalized);
        });
        input.value = recipients.size ? `${[...recipients.values()].join('; ')}; ` : '';
        if (input.id === 'mailTo') {
            // Keep group metadata only for addresses currently present in the To field.
            const current = new Set([...recipients.keys()]);
            for (const address of selectedRecipientGroups.keys()) {
                if (!current.has(address)) selectedRecipientGroups.delete(address);
            }
            if (groupName) {
                addresses.forEach(address => {
                    const normalized = address.trim().toLocaleLowerCase();
                    if (normalized) selectedRecipientGroups.set(normalized, groupName);
                });
            } else {
                addresses.forEach(address => selectedRecipientGroups.delete(address.trim().toLocaleLowerCase()));
            }
        }
        $(`${input.id}Suggestions`).hidden = true;
        input.setAttribute('aria-expanded', 'false');
        input.focus();
    }


    async function sendEmail(event) {
        event.preventDefault();

        const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
        const cc = $('mailCc').value.trim().replace(/[;,]\s*$/, '');
        const subject = $('mailSubject').value.trim();
        const message = $('mailMessage').value;

        const normalizeEmails = value =>
            (value || '').split(/[;,]/).map(email => email.trim()).filter(Boolean);
        const toEmails = [...new Set(normalizeEmails(to).map(email => email))];
        const ccEmails = [...new Set(normalizeEmails(cc).map(email => email))];

        if (!toEmails.length) {
            showEmailError('Enter at least one recipient or select a group.');
            $('mailTo').focus();
            return;
        }
        if (!subject) {
            showEmailError('Subject is required.');
            $('mailSubject').focus();
            return;
        }

        const validEmail = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
        if (![...toEmails, ...ccEmails].every(email => validEmail.test(email))) {
            showEmailError('Please enter valid email addresses in To and CC.');
            return;
        }

        const toSet = new Set(toEmails.map(email => email.toLowerCase()));
        const duplicateCc = ccEmails.filter(email => toSet.has(email.toLowerCase()));
        if (duplicateCc.length) {
            showEmailError(
                `${[...new Set(duplicateCc)].join(', ')} already present in To. Please remove ${duplicateCc.length === 1 ? 'this address' : 'these addresses'} from CC.`
            );
            $('mailCc').focus();
            return;
        }

        // Build one message per selected group, plus one message per individual/manual To address.
        const groupedTo = new Map();
        const individualTo = [];
        toEmails.forEach(address => {
            const groupName = selectedRecipientGroups.get(address.toLocaleLowerCase());
            if (groupName) {
                if (!groupedTo.has(groupName)) groupedTo.set(groupName, []);
                groupedTo.get(groupName).push(address);
            } else {
                individualTo.push(address);
            }
        });
        const deliveries = [
            ...[...groupedTo.entries()].map(([groupName, addresses]) => ({ label: groupName, to: addresses })),
            ...individualTo.map(address => ({ label: address, to: [address] }))
        ];

        const button = $('sendEmail');
        button.disabled = true;
        button.textContent = 'Sending Mail...';
        showEmailError('');

        try {
            const msal = await resolveCglMsalInstance();
            let account = msal.getActiveAccount();
            if (!account) {
                const accounts = msal.getAllAccounts();
                account = accounts.length ? accounts[0] : null;
            }
            if (!account) {
                const loginResult = await msal.loginPopup({ scopes: ['User.Read', 'Mail.Send'] });
                account = loginResult.account;
                if (account) msal.setActiveAccount(account);
            }
            if (!account) throw new Error('Microsoft 365 sign-in was not completed.');

            let tokenResult;
            try {
                tokenResult = await msal.acquireTokenSilent({ account, scopes: ['User.Read', 'Mail.Send'] });
            } catch (_) {
                tokenResult = await msal.acquireTokenPopup({ account, scopes: ['User.Read', 'Mail.Send'] });
            }
            if (!tokenResult?.accessToken)
                throw new Error('Unable to obtain Microsoft Graph access token.');

            const jwt = sessionStorage.getItem('authToken') || '';
            if (!jwt || !loginId)
                throw new Error('Your application session has expired. Please log in again.');

            async function getCglFile(format) {
                const url =
                    `/api/cgl/slips/${quoteId}/export` +
                    `?quotationId=${encodeURIComponent(quotationId)}` +
                    `&format=${encodeURIComponent(format)}`;
                const response = await fetch(url, {
                    method: 'GET',
                    headers: { 'X-Login-Id': loginId, Authorization: `Bearer ${jwt}` }
                });
                if (!response.ok) {
                    const result = await response.json().catch(() => null);
                    throw new Error(
                        result?.message || result?.title ||
                        `${format.toUpperCase()} generation failed (${response.status}).`
                    );
                }
                const blob = await response.blob();
                if (!blob.size) throw new Error(`${format.toUpperCase()} file is empty.`);
                return {
                    name: getExportFileName(response, format),
                    contentType: format === 'xlsx'
                        ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                        : 'application/pdf',
                    blob
                };
            }

            const files = [await getCglFile('xlsx'), await getCglFile('pdf')];

            // Add user-selected documents to the attachment list sent through Graph.
            cglUploadedDocuments.forEach(item => files.push({
                name: item.file.name,
                contentType: item.file.type || 'application/octet-stream',
                blob: item.file
            }));

            const maxCombinedBytes = 2.5 * 1024 * 1024;
            const totalBytes = files.reduce((sum, file) => sum + file.blob.size, 0);
            if (totalBytes > maxCombinedBytes) {
                throw new Error('Combined Excel, PDF, and uploaded documents exceed 2.5 MB. Please reduce file sizes before sending.');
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

            const attachments = await Promise.all(files.map(async file => ({
                '@odata.type': '#microsoft.graph.fileAttachment',
                name: file.name,
                contentType: file.contentType,
                contentBytes: await blobToBase64(file.blob)
            })));

            async function graphSend(toAddresses, ccAddresses, mailSubject, mailBody) {
                const graphMessage = {
                    message: {
                        subject: mailSubject,
                        body: { contentType: 'Text', content: mailBody },
                        toRecipients: toAddresses.map(address => ({ emailAddress: { address } })),
                        ccRecipients: ccAddresses.map(address => ({ emailAddress: { address } })),
                        attachments
                    },
                    saveToSentItems: true
                };
                const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${tokenResult.accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify(graphMessage)
                });
                if (!response.ok) {
                    const detail = (await response.text()).substring(0, 700);
                    throw new Error(`Microsoft Graph sendMail failed (${response.status}): ${detail}`);
                }
            }

            let sentCount = 0;
            for (const delivery of deliveries) {
                await graphSend(delivery.to, ccEmails, subject, message);
                sentCount++;
            }

            // CC recipients get a separate summary listing all To addresses in the body.
            // This avoids exposing different To groups to one another or duplicating To delivery.
            if (ccEmails.length) {
                const summaryBody =
                    `${message ? message.trim() + '\n\n' : ''}` +
                    `To Recipients Summary:\n${toEmails.join('\n')}`;
                await graphSend(ccEmails, [], `${subject} — To Recipients Summary`, summaryBody);
            }

            closeEmailDialog();
            cglUploadedDocuments = [];
            renderCglUploadedDocuments();
            const uploadedCount = cglUploadedDocuments.length;
            const successText = `CGL email sent in ${sentCount} group/individual message(s) with Excel and PDF` +
                (uploadedCount ? ` and ${uploadedCount} uploaded document(s)` : '') +
                ` attached.` +
                (ccEmails.length ? ' A separate To-recipient summary was also sent to CC recipients.' : '');
            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'success',
                    title: 'Mail Sent Successfully',
                    text: successText,
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                showMessage(successText, true);
            }
        } catch (error) {
            console.error('CGL direct Microsoft 365 email error:', error);
            showEmailError(error.message || 'Unable to send the email.');
        } finally {
            button.disabled = false;
            button.textContent = 'Send Mail';
        }
    }


    // New Send to Insurance Company feature. Existing Send Mail popup remains unchanged.
    function ensureInsuranceCompanyUi() {
        // Keep the existing Send Mail UI unchanged; add this separate feature once.
        if ($('openInsuranceCompany')) return;

        const existingButton = $('openEmail');
        if (!existingButton) return;

        const button = document.createElement('button');
        button.type = 'button';
        button.id = 'openInsuranceCompany';
        button.className = existingButton.className;
        button.textContent = 'Send to Insurance Company';
        button.style.marginLeft = '8px';

        // Hide Send to Insurance Company button
        button.hidden = false;
        button.style.display = 'none';
        existingButton.insertAdjacentElement('afterend', button);

        const overlay = document.createElement('div');
        overlay.id = 'insuranceCompanyOverlay';
        overlay.hidden = true;
        overlay.style.cssText = 'position:fixed;inset:0;z-index:10000;background:rgba(0,0,0,.55);display:none;align-items:center;justify-content:center;padding:16px;';
        overlay.innerHTML = `
            <section role="dialog" aria-modal="true" aria-labelledby="insuranceCompanyTitle"
                 style="background:#fff;color:#222;width:min(560px,100%);max-height:85vh;overflow:auto;border-radius:8px;padding:22px;box-shadow:0 8px 30px rgba(0,0,0,.25);">
                <h2 id="insuranceCompanyTitle" style="margin:0 0 16px;">Send to Insurance Company</h2>
                <label for="insuranceCompanySelect" style="display:block;margin-bottom:6px;">Insurance Company</label>
                <select id="insuranceCompanySelect" style="width:100%;padding:9px;margin-bottom:16px;">
                    <option value="">Select Insurance Company</option>
                </select>
                <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:6px;">
                    <label for="insuranceCompanyRecipients">Select recipients</label>
                    <button type="button" id="insuranceCompanySelectAll" style="font-size:12px;">Select all</button>
                </div>
                <div id="insuranceCompanyRecipients" style="border:1px solid #ddd;border-radius:4px;padding:10px;min-height:60px;max-height:220px;overflow:auto;">
                    Select an insurance company first.
                </div>
                <div id="insuranceCompanyStatus" role="status" style="margin-top:12px;color:#b42318;"></div>
                <div style="display:flex;justify-content:flex-end;gap:8px;margin-top:18px;">
                    <button type="button" id="cancelInsuranceCompany">Cancel</button>
                    <button type="button" id="sendInsuranceCompanyRfq">Send RFQ</button>
                </div>
            </section>`;
        document.body.appendChild(overlay);

        button.addEventListener('click', openInsuranceCompanyPopup);
        $('cancelInsuranceCompany').addEventListener('click', closeInsuranceCompanyPopup);
        $('insuranceCompanySelect').addEventListener('change', loadInsuranceCompanyRecipients);
        $('insuranceCompanySelectAll').addEventListener('click', () => {
            document.querySelectorAll('.insurance-company-recipient').forEach(cb => cb.checked = true);
        });
        $('sendInsuranceCompanyRfq').addEventListener('click', sendRfqToInsuranceCompany);
        overlay.addEventListener('click', event => {
            if (event.target === overlay) closeInsuranceCompanyPopup();
        });
    }

    async function openInsuranceCompanyPopup() {
        const overlay = $('insuranceCompanyOverlay');
        overlay.hidden = false;
        overlay.style.display = 'flex';
        $('insuranceCompanyStatus').textContent = '';
        const select = $('insuranceCompanySelect');
        select.replaceChildren(new Option('Loading companies...', ''));
        $('insuranceCompanyRecipients').textContent = 'Select an insurance company first.';
        try {
            const result = await request('/api/cgl/insurance-companies');
            // Support either a plain array or common API wrappers such as { data: [...] }.
            const companies = Array.isArray(result) ? result
                : Array.isArray(result?.data) ? result.data
                : Array.isArray(result?.companies) ? result.companies
                : Array.isArray(result?.items) ? result.items
                : [];
            select.replaceChildren(new Option('Select Insurance Company', ''));

            companies.forEach(company => {
                const companyId = company.companyId ?? company.CompanyId ??
                    company.pk_CompanyID ?? company.PK_CompanyID ?? company.id ?? company.Id;
                const companyName = company.companyName ?? company.CompanyName ??
                    company.name ?? company.Name;
                if (companyId == null || !String(companyName ?? '').trim()) return;

                const option = new Option(String(companyName).trim(), String(companyId));
                select.appendChild(option);
            });

            if (!companies.length) {
                $('insuranceCompanyStatus').textContent =
                    'No insurance companies returned by the API. Check the controller response and active company records.';
            } else if (select.options.length === 1) {
                $('insuranceCompanyStatus').textContent =
                    'The API returned company records, but their ID/name fields were not recognized. Check the API JSON field names.';
            }
        } catch (error) {
            $('insuranceCompanyStatus').textContent =
                `Unable to load insurance companies: ${error.message || 'API request failed.'}`;
            console.error('Load insurance companies failed:', error);
        }
    }

    function closeInsuranceCompanyPopup() {
        const overlay = $('insuranceCompanyOverlay');
        if (!overlay) return;
        overlay.hidden = true;
        overlay.style.display = 'none';
    }

    async function loadInsuranceCompanyRecipients() {
        const companyId = $('insuranceCompanySelect').value;
        const container = $('insuranceCompanyRecipients');
        container.textContent = '';

        if (!companyId) {
            container.textContent = 'Select an insurance company first.';
            return;
        }

        container.textContent = 'Loading recipients...';
        $('insuranceCompanyStatus').textContent = '';
        try {
            const recipientResult = await request(
                `/api/cgl/insurance-companies/${encodeURIComponent(companyId)}/recipients`);
            const recipients = Array.isArray(recipientResult) ? recipientResult
                : Array.isArray(recipientResult?.data) ? recipientResult.data
                : Array.isArray(recipientResult?.recipients) ? recipientResult.recipients
                : Array.isArray(recipientResult?.items) ? recipientResult.items
                : [];
            container.textContent = '';

            if (!recipients.length) {
                container.textContent = 'No active recipients found for this company.';
                return;
            }

            recipients.forEach(recipient => {
                const label = document.createElement('label');
                label.style.cssText = 'display:flex;gap:8px;align-items:center;margin:7px 0;';
                const checkbox = document.createElement('input');
                checkbox.type = 'checkbox';
                checkbox.className = 'insurance-company-recipient';
                checkbox.value = recipient.loginId ?? recipient.LoginId ?? recipient.loginID ?? '';
                checkbox.dataset.email = recipient.email ?? recipient.Email ?? recipient.loginEmail ?? recipient.LoginEmail ?? '';
                checkbox.dataset.portalUrl = recipient.portalUrl ?? recipient.PortalUrl ?? '';
                checkbox.dataset.loginPassword = recipient.loginPassword ?? recipient.LoginPassword ?? '';
                // Login ID displayed in the email comes from User_Login_master.login_Name.
                checkbox.dataset.loginName = recipient.loginName ?? recipient.LoginName ??
                    recipient.login_Name ?? recipient.Login_Name ?? recipient.userName ?? recipient.UserName ?? '';
                const userName = checkbox.dataset.loginName;
                const email = checkbox.dataset.email;
                const text = document.createElement('span');
                text.textContent = `${userName} (${email})`;
                label.append(checkbox, text);
                container.appendChild(label);
            });
        } catch (error) {
            container.textContent = '';
            $('insuranceCompanyStatus').textContent = error.message || 'Unable to load recipients.';
        }
    }

    async function sendRfqToInsuranceCompany() {
        const companyId = Number($('insuranceCompanySelect').value);
        const selected = Array.from(
            document.querySelectorAll('.insurance-company-recipient:checked'));
        const recipientLoginIds = selected.map(cb => Number(cb.value));
        const recipientEmails = selected.map(cb => cb.dataset.email).filter(Boolean);

        if (!companyId) {
            $('insuranceCompanyStatus').textContent = 'Please select an insurance company.';
            return;
        }
        if (!recipientLoginIds.length || !recipientEmails.length) {
            $('insuranceCompanyStatus').textContent = 'Please select at least one recipient.';
            return;
        }
        if (!quoteId || !quotationId) {
            $('insuranceCompanyStatus').textContent = 'Quote ID or Quotation ID is missing.';
            return;
        }

        const sendButton = $('sendInsuranceCompanyRfq');
        sendButton.disabled = true;
        sendButton.textContent = 'Sending...';
        $('insuranceCompanyStatus').textContent = '';

        try {
            // Reuse the existing MSAL setup and the CGL Excel/PDF export APIs.
            const msal = await resolveCglMsalInstance();
            let account = msal.getActiveAccount();
            if (!account) {
                const accounts = msal.getAllAccounts();
                account = accounts.length ? accounts[0] : null;
            }
            if (!account) {
                const loginResult = await msal.loginPopup({ scopes: ['User.Read', 'Mail.Send'] });
                account = loginResult.account;
                if (account) msal.setActiveAccount(account);
            }
            if (!account) throw new Error('Microsoft 365 sign-in was not completed.');

            let tokenResult;
            try {
                tokenResult = await msal.acquireTokenSilent({
                    account,
                    scopes: ['User.Read', 'Mail.Send']
                });
            } catch (_) {
                tokenResult = await msal.acquireTokenPopup({
                    account,
                    scopes: ['User.Read', 'Mail.Send']
                });
            }
            if (!tokenResult?.accessToken)
                throw new Error('Unable to obtain Microsoft Graph access token.');

            const jwt = sessionStorage.getItem('authToken') || '';
            if (!jwt || !loginId)
                throw new Error('Your application session has expired. Please log in again.');

            async function getRfqFile(format) {
                const response = await fetch(
                    `/api/cgl/slips/${quoteId}/export?quotationId=${encodeURIComponent(quotationId)}&format=${format}`,
                    {
                        headers: {
                            'X-Login-Id': loginId,
                            'Authorization': `Bearer ${jwt}`
                        }
                    });
                if (!response.ok) {
                    const body = await response.json().catch(() => null);
                    throw new Error(body?.message || `${format.toUpperCase()} export failed (${response.status}).`);
                }
                const blob = await response.blob();
                if (!blob.size) throw new Error(`${format.toUpperCase()} file is empty.`);
                return {
                    name: getExportFileName(response, format),
                    contentType: format === 'xlsx'
                        ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                        : 'application/pdf',
                    blob
                };
            }

            const files = [await getRfqFile('xlsx'), await getRfqFile('pdf')];
            const totalBytes = files.reduce((sum, file) => sum + file.blob.size, 0);
            if (totalBytes > 2.5 * 1024 * 1024)
                throw new Error('Excel and PDF attachments exceed 2.5 MB.');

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

            const attachments = await Promise.all(files.map(async file => ({
                '@odata.type': '#microsoft.graph.fileAttachment',
                name: file.name,
                contentType: file.contentType,
                contentBytes: await blobToBase64(file.blob)
            })));

            const quoteNumber =
                slip?.quote?.quoteNumber ??
                slip?.quote?.QuoteNumber ??
                String(quoteId);
            const subject = `CGL RFQ - ${quoteNumber}`;

            // Recipient login IDs come from the selected recipient checkboxes.
            // Portal URL is returned by GET /api/cgl/insurance-companies/{companyId}/recipients.
            const portalUrl = selected[0]?.dataset.portalUrl || '';
            // Use login_Name values returned by the recipients API, not numeric PK LoginId values.
            const selectedLoginNames = selected
                .map(cb => cb.dataset.loginName)
                .filter(Boolean);
            const selectedLoginPassword = selected
                .map(cb => cb.dataset.loginPassword)
                .filter(Boolean);

            const body =
                `Dear Insurance Company,\n\n` +
                `Please find attached the CGL quotation slip for your review.\n\n` +
                `Quote Number: ${quoteNumber}\n\n` +
                `Insurance Company Portal: ${portalUrl || 'Please contact Arron Insurance Brokers for the portal link.'}\n` +
                `Login ID(s): ${selectedLoginNames.length ? selectedLoginNames.join(', ') : 'Please contact Arron Insurance Brokers.'}\n` +
                `Login Password(s): ${selectedLoginPassword.length ? selectedLoginPassword.join(', ') : 'Please contact Arron Insurance Brokers.'}\n\n` +
                `Please log in to the portal to review the RFQ.\n\n` +
                `Regards,\nAdani Insuarance `;

            const graphResponse = await fetch(
                'https://graph.microsoft.com/v1.0/me/sendMail',
                {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${tokenResult.accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify({
                        message: {
                            subject,
                            body: { contentType: 'Text', content: body },
                            toRecipients: recipientEmails.map(address => ({
                                emailAddress: { address }
                            })),
                            attachments
                        },
                        saveToSentItems: true
                    })
                });

            if (!graphResponse.ok) {
                const detail = (await graphResponse.text()).substring(0, 700);
                throw new Error(`Microsoft Graph sendMail failed (${graphResponse.status}): ${detail}`);
            }

            // Save assignment only after Graph reports successful send.
            const assignment = await request('/api/cgl/rfq/assign', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    quoteId,
                    quotationId,
                    companyId,
                    productCode: 'CGL',
                    recipientLoginIds
                })
            });

            closeInsuranceCompanyPopup();
            const successText = 'RFQ email sent and assignment saved successfully.';
            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'success',
                    title: 'RFQ Sent Successfully',
                    text: successText,
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                showMessage(successText, true);
            }
        } catch (error) {
            console.error('Send RFQ to insurance company failed:', error);
            $('insuranceCompanyStatus').textContent =
                error.message || 'Unable to send RFQ.';
        } finally {
            sendButton.disabled = false;
            sendButton.textContent = 'Send RFQ';
        }
    }

    async function exportDocument(format) {
        const buttonId = {
            xlsx: 'exportExcel',
            doc: 'exportWord',
            pdf: 'exportPdf'
        }[format];
        const button = $(buttonId);
        button.disabled = true;
        try {
            // const response = await fetch(
            //     `/api/cgl/slips/${quoteId}/export?quotationId=${quotationId}&format=${format}`,
            //     { headers: { 'X-Login-Id': loginId } });

            const token = sessionStorage.getItem('authToken') || '';

            if (!token) {
                window.location.replace('/AdminLogin.html');
                return;
            }

            const response = await fetch(
                `/api/cgl/slips/${quoteId}/export?quotationId=${quotationId}&format=${format}`,
                {
                    headers: {
                        'X-Login-Id': loginId,
                        'Authorization': `Bearer ${token}`
                    }
                }
            );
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
            try {
                return decodeURIComponent(encodedName);
            } catch {
                return `CGL_GenerateSlip_${quoteId}.${format}`;
            }
        }
        return plainName || `CGL_GenerateSlip_${quoteId}.${format}`;
    }

    function printSlip() {
        const sections = [...document.querySelectorAll('.cgl-slip-section')];
        const previousStates = sections.map(section => ({
            section,
            expanded: section.querySelector('.cgl-slip-section-head').getAttribute('aria-expanded') === 'true'
        }));

        previousStates.forEach(({ section }) => {
            section.classList.remove('collapsed');
            const head = section.querySelector('.cgl-slip-section-head');
            head.setAttribute('aria-expanded', 'true');
            section.querySelector('.cgl-slip-section-content').hidden = false;
            section.querySelector('.section-arrow').textContent = '⌃';
        });

        window.addEventListener('afterprint', () => {
            previousStates.forEach(({ section, expanded }) => {
                section.classList.toggle('collapsed', !expanded);
                const head = section.querySelector('.cgl-slip-section-head');
                head.setAttribute('aria-expanded', String(expanded));
                section.querySelector('.cgl-slip-section-content').hidden = !expanded;
                section.querySelector('.section-arrow').textContent = expanded ? '⌃' : '⌄';
            });
        }, { once: true });

        window.print();
    }

    // async function request(url, options = {}) {
    //     const response = await fetch(url, {
    //         ...options,
    //         headers: {
    //             'X-Login-Id': loginId,
    //             ...(options.headers || {})
    //         }
    //     });
    //     if (!response.ok) {
    //         const body = await response.json().catch(() => null);
    //         throw new Error(body?.message || body?.title || `Request failed (${response.status}).`);
    //     }
    //     return response.json();
    // }  HZ

    async function request(url, options = {}) {
        const token = sessionStorage.getItem('authToken') || '';

        if (!token) {
            window.location.replace('/AdminLogin.html');
            throw new Error('JWT token not found. Please login again.');
        }

        const response = await fetch(url, {
            ...options,
            headers: {
                'X-Login-Id': loginId,
                'Authorization': `Bearer ${token}`,
                ...(options.headers || {})
            }
        });

        if (!response.ok) {
            const body = await response.json().catch(() => null);
            throw new Error(
                body?.message ||
                body?.title ||
                `Request failed (${response.status}).`
            );
        }

        return response.json();
    }

    function selectedItems(allItems, ids) {
        const selected = new Set(ids.map(Number));
        return allItems
            .filter(item => selected.has(Number(item.id ?? item.Id)))
            .map(item => item.itemText ?? item.ItemText);
    }

    function renderSlip() {
        const quote = slip.quote;
        $('rfqSection').hidden = false;
        $('rfqContent').innerHTML = [
            rfqRow(1, 'Quote Number', quote.quoteNumber ?? quote.QuoteNumber ?? ''),
            rfqRow(2, 'Name of Insured', formatInsured(quote.insuredName ?? quote.InsuredName ?? '')),
            rfqRow(3, 'Address', escapeHtml(quote.address ?? quote.Address ?? '').replace(/\r?\n/g, '<br>')),
            rfqRow(4, 'Type of Policy', 'Commercial General Liability (CGL)'),
            rfqRow(5, 'Policy Period', formatDateRange(quote)),
            rfqRow(6, 'Sum Insured (Rs.)', formatAmount(quote.sumInsured ?? quote.SumInsured))
        ].join('');

        const locations = quote.locations ?? quote.Locations ?? [];
        $('annexSection').hidden = locations.length === 0;
        if (locations.length) renderAnnexure(locations);

        $('clausesSection').hidden = slip.clauses.length === 0;
        $('clausesContent').innerHTML = renderList(slip.clauses);
        $('requirementsSection').hidden = slip.requirements.length === 0;
        $('requirementsContent').innerHTML = renderList(slip.requirements);

        const notes = quote.notes ?? quote.Notes ?? '';
        $('notesSection').hidden = !notes.trim();
        $('notesContent').innerHTML = notes
            ? `<div class="cgl-slip-list-box">${escapeHtml(notes).replace(/\r?\n/g, '<br>')}</div>`
            : '';
    }

    function renderAnnexure(locations) {
        const headers = [
            'Sr. No.', 'Type of Plant', 'Ops / Project', 'Entity',
            'SPV Name', 'Location', 'Site', 'MW-AC', 'Limit (Rs.)',
            'Annual Turnover (Rs.)'
        ];
        const ordered = [...locations].sort((a, b) =>
            Number(a.locationNo ?? a.LocationNo) - Number(b.locationNo ?? b.LocationNo));
        let mwAc = 0;
        let limit = 0;
        let turnover = 0;
        const rows = ordered.map((location, index) => {
            const valueMwAc = Number(location.mwAc ?? location.MwAc ?? 0);
            const valueLimit = Number(location.limitInCr ?? location.LimitInCr ?? 0);
            const valueTurnover = Number(location.annualTurnoverInCr ?? location.AnnualTurnoverInCr ?? 0);
            mwAc += valueMwAc;
            limit += valueLimit;
            turnover += valueTurnover;
            return `<tr><td>${index + 1}</td>
                <td>${escapeHtml(location.typeOfPlant ?? location.TypeOfPlant ?? '')}</td>
                <td>${escapeHtml(location.opsProject ?? location.OpsProject ?? '')}</td>
                <td class="left">${escapeHtml(location.entityName ?? location.EntityName ?? '')}</td>
                <td>${escapeHtml(buildSpvShortName(location.entityName ?? location.EntityName ?? ''))}</td>
                <td>${escapeHtml(location.location ?? location.Location ?? '')}</td>
                <td>${escapeHtml(location.site ?? location.Site ?? '')}</td>
                <td>${formatAmount(valueMwAc)}</td><td>${formatAmount(valueLimit)}</td>
                <td>${formatAmount(valueTurnover)}</td></tr>`;
        });
        $('annexureContent').innerHTML = `<table class="cgl-slip-table">
            <colgroup>
                <col style="width:4%"><col style="width:9%"><col style="width:9%">
                <col style="width:17%"><col style="width:9%"><col style="width:10%">
                <col style="width:10%"><col style="width:8%"><col style="width:11%">
                <col style="width:13%">
            </colgroup>
            <thead><tr>${headers.map(header => `<th>${escapeHtml(header)}</th>`).join('')}</tr></thead>
            <tbody>${rows.join('')}</tbody>
            <tfoot><tr><td colspan="7">TOTAL</td><td>${formatAmount(mwAc)}</td>
            <td>${formatAmount(limit)}</td><td>${formatAmount(turnover)}</td></tr></tfoot>
            </table>`;
    }

    function rfqRow(number, label, value) {
        return `<div class="cgl-slip-rfq-row"><span class="cgl-slip-rfq-number">${number}</span>
            <strong>${escapeHtml(label)}</strong><span>${value}</span></div>`;
    }

    function renderList(items) {
        return `<div class="cgl-slip-list-box"><ul class="cgl-slip-list">
            ${items.map(item => `<li>${escapeHtml(item)}</li>`).join('')}</ul></div>`;
    }

    function formatInsured(value) {
        return value.split(',').map(name => name.trim()).filter(Boolean).map(escapeHtml).join('<br>');
    }

    function formatDateRange(quote) {
        const start = quote.inceptionDate ?? quote.InceptionDate;
        const end = quote.expiryDate ?? quote.ExpiryDate;
        if (!start || !end) return '';
        return `${formatDate(start)} to ${formatDate(end)} (Both Days Inclusive)`;
    }

    function formatDate(value) {
        const [year, month, day] = String(value).slice(0, 10).split('-').map(Number);
        return new Date(Date.UTC(year, month - 1, day)).toLocaleDateString('en-GB', {
            day: '2-digit', month: 'short', year: 'numeric', timeZone: 'UTC'
        }).replace(/ /g, '-');
    }

    function formatAmount(value) {
        const amount = Number(value);
        return Number.isFinite(amount)
            ? new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(amount)
            : '';
    }

    function buildSpvShortName(entityName) {
        const cleaned = entityName.replace(/\([^)]*\)/g, ' ');
        const hasMixedCase = /[a-z]/.test(cleaned);
        const numberWords = {
            one: 1, two: 2, three: 3, four: 4, five: 5, six: 6, seven: 7, eight: 8,
            nine: 9, ten: 10, eleven: 11, twelve: 12, thirteen: 13, fourteen: 14,
            fifteen: 15, sixteen: 16, seventeen: 17, eighteen: 18, nineteen: 19,
            twenty: 20, thirty: 30, forty: 40, fifty: 50, sixty: 60, seventy: 70,
            eighty: 80, ninety: 90
        };
        const result = [];
        let pendingNumber = -1;
        for (const word of cleaned.split(/[\s\-/.,]+/).filter(Boolean)) {
            const number = numberWords[word.toLowerCase()];
            if (number !== undefined) {
                if (pendingNumber >= 20 && pendingNumber % 10 === 0 && number < 10) pendingNumber += number;
                else {
                    if (pendingNumber >= 0) result.push(String(pendingNumber));
                    pendingNumber = number;
                }
            } else {
                if (pendingNumber >= 0) {
                    result.push(String(pendingNumber));
                    pendingNumber = -1;
                }
                if (hasMixedCase && word.length >= 2 && word === word.toUpperCase() && /[A-Z]/.test(word))
                    result.push(word);
                else if (/^\p{L}/u.test(word))
                    result.push(word[0].toUpperCase());
            }
        }
        if (pendingNumber >= 0) result.push(String(pendingNumber));
        return result.join('');
    }

    function showMessage(text, success, title = 'Unable to load slip', targetId = 'slipMessage') {
        const message = $(targetId);
        if (!text) {
            message.hidden = true;
            message.textContent = '';
            return;
        }
        message.textContent = text;
        message.className = `cgl-message ${success ? 'success' : 'error'}`;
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
