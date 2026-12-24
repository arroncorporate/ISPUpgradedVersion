(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const params = new URLSearchParams(window.location.search);
    const quoteId = Number(params.get('quoteId') || 0);
    const quotationId = Number(params.get('quotationId') || 0);
    const emailSearchStates = new Map();
    const emailRecipientCache = new Map();
    const selectedRecipientGroups = new Map();
    const currency = new Intl.NumberFormat('en-IN', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });
    let quote = null;
    let exporting = false;
    let msalInitialization = null;

    document.addEventListener('DOMContentLoaded', () => void initialize());

    async function initialize() {
        const loginName = sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID');
        if (loginName) $('welcomeUser').textContent = `Welcome ${loginName}`;
        $('logoutBtn').addEventListener('click', () => {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
        });
        $('printSlip').addEventListener('click', () => window.print());
        $('openMail').addEventListener('click', openMail);
        $('closeMail').addEventListener('click', closeMail);
        $('cancelMail').addEventListener('click', closeMail);
        $('mailOverlay').addEventListener('click', event => {
            if (event.target === $('mailOverlay')) closeMail();
        });
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && !$('mailOverlay').hidden) closeMail();
        });
        $('emailForm').addEventListener('submit', event => void sendEmail(event));
        $('mailAttachmentList').addEventListener('click', removeAttachment);
        ['mailTo', 'mailCc'].forEach(id => $(id).addEventListener('input', searchEmailRecipients));
        $('mailTo').addEventListener('input', updateSelectedRecipientGroups);
        document.addEventListener('click', event => {
            if (!event.target.closest('.do-slip-mail-recipient-wrap'))
                closeEmailSuggestions();
        });
        $('connectMicrosoft365Button').addEventListener('click', () => void connectMicrosoft365());
        document.querySelectorAll('[data-export-format]').forEach(button => {
            button.addEventListener('click', () => void exportSlip(button));
        });
        document.querySelectorAll('.do-slip-section-head').forEach(button => {
            button.addEventListener('click', () => toggleSection(button));
        });

        if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
            !Number.isSafeInteger(quotationId) || quotationId <= 0) {
            setLoading(false);
            showMessage('A valid quoteId and quotationId are required to generate the D&O RFQ.', 'error');
            return;
        }

        const calculationUrl = new URL('directors-officers-calc.html', window.location.href);
        calculationUrl.searchParams.set('quoteId', String(quoteId));
        calculationUrl.searchParams.set('quotationId', String(quotationId));
        const locationId = params.get('locationId');
        if (locationId) calculationUrl.searchParams.set('locationId', locationId);
        $('backToQuote').href = calculationUrl.href;
        setLoading(true, 'Loading quotation...');
        try {
            const [loadedQuote, options, insurers] = await Promise.all([
                request(`/api/directors-officers/quotations/${quoteId}?quotationId=${quotationId}`),
                request('/api/directors-officers/coverage-options'),
                request('/api/common/insurance-companies')
            ]);
            if (Number(loadedQuote.quoteId) !== quoteId ||
                Number(loadedQuote.quotationId) !== quotationId)
                throw new Error('The quotation reference does not match the requested D&O quotation.');
            if (loadedQuote.status !== 'Generated')
                throw new Error('Save the quotation and select Generate Slip before opening the RFQ page.');

            const companies = Array.isArray(insurers) ? insurers : insurers?.data;
            if (!Array.isArray(companies))
                throw new Error('The insurance company lookup returned an unexpected response.');
            const insurer = companies.find(item =>
                Number(item.id ?? item.Id) === Number(loadedQuote.insuranceCompanyId));
            if (!insurer)
                throw new Error('The quotation insurance company is no longer available.');

            quote = loadedQuote;
            document.title = `D&O RFQ - ${quote.quoteNumber}`;
            $('mailSubject').value = `Request for Quotation - Directors & Officers ${quote.quoteNumber}`;
            renderMailAttachments();
            renderQuote(insurer.companyName ?? insurer.CompanyName, Array.isArray(options) ? options : options?.data);
            $('slipActions').hidden = false;
        } catch (error) {
            showMessage(error.message, 'error');
        } finally {
            setLoading(false);
        }
    }

    async function request(url, options = {}) {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const headers = token ? { Authorization: `Bearer ${token}` } : {};
        const locationId = new URLSearchParams(window.location.search).get('locationId') ||
            sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') || '';
        if (locationId) headers['X-Location-Id'] = locationId;
        const response = await fetch(url, { ...options, headers });
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        if (!response.ok) {
            let message = `Request failed (${response.status}).`;
            try {
                const problem = await response.json();
                message = problem.message || problem.title || message;
            } catch (error) {
                console.warn('Unable to parse the D&O API error response.', error);
            }
            throw new Error(message);
        }
        return response.json();
    }

    function renderQuote(insuranceCompanyName, options) {
        renderRows('insuredContent', [
            ['Quote Number', quote.quoteNumber],
            ['Name of Insured', quote.insuredName],
            ['Address', quote.address],
            ['Insurance Company', insuranceCompanyName],
            ['Type of Policy', quote.policyType],
            ['Pending / Prior Date', formatDateOrText(quote.pendingPriorDate)],
            ['Policy Period', `${formatDate(quote.inceptionDate)} to ${formatDate(quote.expiryDate)}`],
            ['Occupation', quote.occupation]
        ].filter(([, value]) => value != null && String(value).trim() !== ''));

        renderRows('termsContent', [
            ['Territory', quote.territory],
            ['Jurisdiction', quote.jurisdiction],
            ['Deductibles', quote.deductibles]
        ].filter(([, value]) => value != null && String(value).trim() !== ''));

        renderRows('limitsContent', [
            ['Primary Limit', formatAmount(quote.primaryLimit)],
            ['Excess Limit', quote.excessLimit],
            ['Side A - Personal Asset Protection', quote.sideALimit],
            ['Side B - Company Indemnification', quote.sideBLimit],
            ['Side C - Securities Claims', quote.sideCLimit],
            ['Side D - Legal Representation Expenses', quote.sideDLimit],
            ['Gross Premium Payable', formatAmount(quote.grossPremiumPayable)]
        ].filter(([, value]) => value != null && String(value).trim() !== ''));

        renderRows('placementContent', [
            ['Quote Capacity', quote.quoteCapacity],
            ['Placement Type', quote.placementType],
            ['Treaty Lead Reinsurer', quote.treatyLeadReinsurer],
            ['Facultative Lead Reinsurer', quote.facultativeLeadReinsurer],
            ['RI Slip', quote.riSlip],
            ['Intermediary Details', quote.intermediaryDetails]
        ].filter(([, value]) => value != null && String(value).trim() !== ''));

        const selectionById = new Map((quote.options || []).map(item =>
            [Number(item.optionId), item]));
        if (!Array.isArray(options))
            throw new Error('The D&O option lookup returned an unexpected response.');
        renderOptions('addonContent', options, selectionById, 'AddOn', 'addonSection');
        renderOptions('coverageContent', options, selectionById, 'Coverage', 'coverageSection');

        const notes = String(quote.notes || '').trim();
        $('notesContent').textContent = notes;
        $('notesContent').classList.add('do-slip-notes');
        $('notesSection').hidden = !notes;
    }

    function renderOptions(containerId, options, selectionById, category, sectionId) {
        const container = $(containerId);
        container.replaceChildren();
        const selectedOptions = options.filter(option =>
            option.category === category && selectionById.get(Number(option.optionId))?.selected);
        $(sectionId).hidden = selectedOptions.length === 0;
        selectedOptions.forEach((option, index) => {
            const selection = selectionById.get(Number(option.optionId));
            const row = document.createElement('div');
            row.className = 'do-slip-row';
            const number = document.createElement('span');
            number.className = 'do-slip-row-number';
            number.textContent = String(index + 1);
            const heading = document.createElement('strong');
            heading.textContent = option.optionName;
            const text = document.createElement('span');
            text.textContent = selection.value || 'Selected';
            row.append(number, heading, text);
            container.appendChild(row);
        });
    }

    function renderRows(containerId, rows) {
        const container = $(containerId);
        container.replaceChildren();
        rows.forEach(([label, value], index) => {
            const row = document.createElement('div');
            row.className = 'do-slip-row';
            const number = document.createElement('span');
            number.className = 'do-slip-row-number';
            number.textContent = String(index + 1);
            const heading = document.createElement('strong');
            heading.textContent = label;
            const text = document.createElement('span');
            text.textContent = value == null || value === '' ? '—' : String(value);
            row.append(number, heading, text);
            container.appendChild(row);
        });
    }

    async function exportSlip(button) {
        if (exporting || !quote) return;
        exporting = true;
        const format = button.dataset.exportFormat;
        document.querySelectorAll('[data-export-format]').forEach(item => {
            item.disabled = true;
        });
        setLoading(true, `Generating ${format.toUpperCase()}...`);
        try {
            const file = await fetchExport(format);
            const objectUrl = URL.createObjectURL(file.blob);
            const link = document.createElement('a');
            link.href = objectUrl;
            link.download = file.name;
            document.body.appendChild(link);
            link.click();
            link.remove();
            window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
            showMessage(`${format.toUpperCase()} RFQ downloaded successfully.`, 'success');
        } catch (error) {
            showMessage(error.message, 'error');
        } finally {
            exporting = false;
            setLoading(false);
            document.querySelectorAll('[data-export-format]').forEach(item => {
                item.disabled = false;
            });
        }
    }

    function openMail() {
        if (!quote) return;
        $('mailMessageStatus').hidden = true;
        $('mailMessageStatus').textContent = '';
        if (!$('attachExcel').checked && !$('attachPdf').checked) {
            $('attachExcel').checked = true;
            $('attachPdf').checked = true;
            renderMailAttachments();
        }
        $('mailOverlay').hidden = false;
        $('mailTo').focus();
    }

    function renderMailAttachments() {
        const container = $('mailAttachmentList');
        container.replaceChildren();
        const attachments = [
            { checkboxId: 'attachExcel', format: 'xlsx', label: 'Excel RFQ' },
            { checkboxId: 'attachPdf', format: 'pdf', label: 'PDF RFQ' }
        ].filter(item => $(item.checkboxId).checked);

        attachments.forEach(item => {
            const row = document.createElement('div');
            row.className = 'do-slip-attachment-row';

            const icon = document.createElement('span');
            icon.className = 'do-slip-attachment-icon';
            icon.setAttribute('aria-hidden', 'true');
            icon.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M21.4 11.1 12.2 20.3a6 6 0 0 1-8.5-8.5l9.2-9.2a4 4 0 0 1 5.7 5.7l-9.2 9.2a2 2 0 0 1-2.8-2.8l8.5-8.5"/></svg>';

            const name = document.createElement('span');
            name.className = 'do-slip-attachment-name';
            name.textContent = `DirectorsOfficers_${quote.quoteNumber}.${item.format}`;

            const remove = document.createElement('button');
            remove.className = 'do-slip-attachment-remove';
            remove.type = 'button';
            remove.dataset.attachmentCheckbox = item.checkboxId;
            remove.setAttribute('aria-label', `Remove ${item.label} attachment`);
            remove.textContent = '\u00D7';

            row.append(icon, name, remove);
            container.appendChild(row);
        });

        if (attachments.length === 0) {
            const empty = document.createElement('div');
            empty.className = 'do-slip-attachment-empty';
            empty.textContent = 'No attachments selected.';
            container.appendChild(empty);
        }
    }

    function removeAttachment(event) {
        const button = event.target.closest('[data-attachment-checkbox]');
        if (!button) return;
        $(button.dataset.attachmentCheckbox).checked = false;
        renderMailAttachments();
    }

    function closeMail() {
        emailSearchStates.forEach(state => {
            window.clearTimeout(state.timer);
            state.controller?.abort();
        });
        emailSearchStates.clear();
        closeEmailSuggestions();
        $('mailOverlay').hidden = true;
    }

    async function connectMicrosoft365() {
        const button = $('connectMicrosoft365Button');
        button.disabled = true;
        button.textContent = 'Connecting...';
        setLoading(true, 'Connecting to Microsoft 365...');
        try {
            await getMicrosoftAccessToken();
            button.textContent = 'Microsoft 365 Connected';
            showMessage('Microsoft 365 connected. You can now send the D&O RFQ by email.', 'success');
        } catch (error) {
            button.textContent = 'Connect Microsoft 365';
            showMessage(error.message || 'Unable to connect Microsoft 365.', 'error');
        } finally {
            button.disabled = false;
            setLoading(false);
        }
    }

    async function getMicrosoftAccessToken() {
        const msal = await resolveMsalInstance();
        let account = msal.getActiveAccount() || msal.getAllAccounts()[0] || null;
        if (!account) {
            const result = await msal.loginPopup({ scopes: ['User.Read', 'Mail.Send'] });
            account = result.account;
            if (account) msal.setActiveAccount(account);
        }
        if (!account) throw new Error('Microsoft 365 sign-in was not completed.');
        try {
            const result = await msal.acquireTokenSilent({ account, scopes: ['User.Read', 'Mail.Send'] });
            if (result?.accessToken) return result.accessToken;
        } catch {
            const result = await msal.acquireTokenPopup({ account, scopes: ['User.Read', 'Mail.Send'] });
            if (result?.accessToken) return result.accessToken;
            throw new Error('Unable to obtain a Microsoft Graph access token.');
        }
        throw new Error('Unable to obtain a Microsoft Graph access token.');
    }

    async function resolveMsalInstance() {
        if (window.msalInstance?.getAllAccounts) return window.msalInstance;
        if (!msalInitialization) {
            msalInitialization = (async () => {
                if (!window.msal?.PublicClientApplication)
                    throw new Error('Microsoft sign-in library is unavailable. Reload the page and try again.');
                const config = window.OutlookGraphConfig;
                if (!config?.clientId || !config?.tenantId)
                    throw new Error('Microsoft 365 configuration is unavailable.');
                if (!['http:', 'https:'].includes(window.location.protocol))
                    throw new Error('Microsoft 365 sign-in requires the application to be opened through its HTTP(S) address.');
                const instance = new window.msal.PublicClientApplication({
                    auth: {
                        clientId: config.clientId,
                        authority: `https://login.microsoftonline.com/${encodeURIComponent(config.tenantId)}`,
                        redirectUri: window.location.origin
                    },
                    cache: { cacheLocation: 'sessionStorage' }
                });
                await instance.initialize();
                window.msalInstance = instance;
                return instance;
            })().catch(error => {
                msalInitialization = null;
                throw error;
            });
        }
        return msalInitialization;
    }

    async function sendEmail(event) {
        event.preventDefault();
        if (!quote) return;
        const to = [...new Set(splitEmails($('mailTo').value))];
        const cc = splitEmails($('mailCc').value);
        const subject = $('mailSubject').value.trim();
        const message = $('mailMessage').value.trim();
        const formats = [];
        if ($('attachExcel').checked) formats.push('xlsx');
        if ($('attachPdf').checked) formats.push('pdf');
        const invalid = [...to, ...cc].find(address =>
            !/^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/.test(address));
        if (!to.length) return showMailError('Enter at least one recipient in the To field.');
        if (invalid) return showMailError(`Enter a valid email address: ${invalid}`);
        const toSet = new Set(to.map(address => address.toLocaleLowerCase()));
        if (cc.some(address => toSet.has(address.toLocaleLowerCase())))
            return showMailError('An email address cannot be included in both To and CC.');
        if (!subject) return showMailError('Enter an email subject.');
        if (!formats.length) return showMailError('Select at least one attachment.');

        const groupedRecipients = new Map();
        const individualRecipients = [];
        to.forEach(address => {
            const groupName = selectedRecipientGroups.get(address.toLocaleLowerCase());
            if (groupName) {
                if (!groupedRecipients.has(groupName))
                    groupedRecipients.set(groupName, []);
                groupedRecipients.get(groupName).push(address);
            } else {
                individualRecipients.push(address);
            }
        });
        const deliveries = [
            ...[...groupedRecipients.entries()].map(([label, addresses]) => ({ label, addresses })),
            ...individualRecipients.map(address => ({ label: address, addresses: [address] }))
        ];

        const sendButton = $('sendEmail');
        sendButton.disabled = true;
        sendButton.textContent = 'Sending Mail...';
        setLoading(true, 'Preparing and sending email...');
        try {
            const accessToken = await getMicrosoftAccessToken();
            const files = await Promise.all(formats.map(fetchExport));
            const attachments = await Promise.all(files.map(async file => ({
                '@odata.type': '#microsoft.graph.fileAttachment',
                name: file.name,
                contentType: file.blob.type || contentTypeFor(file.format),
                contentBytes: await blobToBase64(file.blob)
            })));
            const totalBytes = attachments.reduce(
                (sum, file) => sum + Math.floor(file.contentBytes.length * 3 / 4), 0);
            if (totalBytes > 2.5 * 1024 * 1024)
                throw new Error('The selected attachments exceed 2.5 MB. Reduce the attachment size and try again.');

            const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                method: 'POST',
                headers: {
                    Authorization: `Bearer ${accessToken}`,
                    'Content-Type': 'application/json'
                },
                body: JSON.stringify({
                    message: {
                        subject,
                        body: { contentType: 'Text', content: message },
                        toRecipients: deliveries[0].addresses.map(address => ({ emailAddress: { address } })),
                        ccRecipients: cc.map(address => ({ emailAddress: { address } })),
                        attachments
                    },
                    saveToSentItems: true
                })
            });
            if (!response.ok) {
                const detail = (await response.text()).slice(0, 700);
                throw new Error(`Microsoft Graph sendMail failed (${response.status}): ${detail}`);
            }

            async function sendGraphMessage(toAddresses, ccAddresses, mailSubject, body) {
                const extraResponse = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify({
                        message: {
                            subject: mailSubject,
                            body: { contentType: 'Text', content: body },
                            toRecipients: toAddresses.map(address => ({ emailAddress: { address } })),
                            ccRecipients: ccAddresses.map(address => ({ emailAddress: { address } })),
                            attachments
                        },
                        saveToSentItems: true
                    })
                });
                if (!extraResponse.ok) {
                    const detail = (await extraResponse.text()).slice(0, 700);
                    throw new Error(`Microsoft Graph sendMail failed (${extraResponse.status}): ${detail}`);
                }
            }

            for (const delivery of deliveries.slice(1))
                await sendGraphMessage(delivery.addresses, cc, subject, message);

            if (cc.length) {
                const summaryBody = `${message}\n\nTo Recipients Summary:\n${to.join('\n')}`;
                await sendGraphMessage(cc, [], `${subject} — To Recipients Summary`, summaryBody);
            }

            closeMail();
            showMessage(
                `D&O RFQ email sent in ${deliveries.length} group/individual message(s)` +
                (cc.length ? ', with a separate To-recipient summary sent to CC.' : '.'),
                'success');
        } catch (error) {
            showMailError(error.message || 'Unable to send the D&O RFQ email.');
        } finally {
            sendButton.disabled = false;
            sendButton.textContent = 'Send Mail';
            setLoading(false);
        }
    }

    async function fetchExport(format) {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const response = await fetch(
            `/api/directors-officers/quotations/${quoteId}/${quotationId}/export?format=${encodeURIComponent(format)}`,
            { headers: token ? { Authorization: `Bearer ${token}` } : {} });
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        if (!response.ok) {
            let message = `Unable to prepare the ${format.toUpperCase()} attachment (${response.status}).`;
            try {
                const problem = await response.json();
                message = problem.message || problem.title || message;
            } catch (error) {
                console.warn('Unable to parse the D&O export error response.', error);
            }
            throw new Error(message);
        }
        const blob = await response.blob();
        if (!blob.size) throw new Error(`The ${format.toUpperCase()} attachment is empty.`);
        const disposition = response.headers.get('Content-Disposition') || '';
        const name = splitFileName(disposition) ||
            `DirectorsOfficers_${quote.quoteNumber}.${format}`;
        return { format, blob, name };
    }

    function splitEmails(value) {
        return value.trim().replace(/[;,]\s*$/, '').split(/[;,]/).map(address => address.trim()).filter(Boolean);
    }

    function searchEmailRecipients(event) {
        const input = event.currentTarget;
        const list = $(`${input.id}Suggestions`);
        const state = emailSearchStates.get(input.id) || {};
        window.clearTimeout(state.timer);
        state.controller?.abort();
        state.controller = null;

        const searchTerm = input.value.split(/[;,]/).pop().trim();
        list.replaceChildren();
        list.hidden = true;
        input.setAttribute('aria-expanded', 'false');
        if (searchTerm.length < 2) return;

        const cacheKey = searchTerm.toLocaleLowerCase();
        if (emailRecipientCache.has(cacheKey)) {
            renderEmailSuggestions(input, emailRecipientCache.get(cacheKey), searchTerm);
            return;
        }

        state.timer = window.setTimeout(async () => {
            state.controller = new AbortController();
            try {
                const recipients = await request(
                    `/api/directors-officers/recipient-search?searchTerm=${encodeURIComponent(searchTerm)}`,
                    { signal: state.controller.signal });
                if (input.value.split(/[;,]/).pop().trim().toLocaleLowerCase() !== cacheKey)
                    return;
                if (!Array.isArray(recipients))
                    throw new Error('The email recipient lookup returned an unexpected response.');
                emailRecipientCache.set(cacheKey, recipients);
                if (emailRecipientCache.size > 50)
                    emailRecipientCache.delete(emailRecipientCache.keys().next().value);
                renderEmailSuggestions(input, recipients, searchTerm);
            } catch (error) {
                if (error.name !== 'AbortError')
                    renderEmailSuggestionMessage(input, error.message || 'Unable to search email recipients.');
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
            const name = recipient.groupName.trim();
            const key = name.toLocaleLowerCase();
            if (!key || !key.includes(searchTerm.toLocaleLowerCase())) return;
            if (!groups.has(key))
                groups.set(key, { name, addresses: new Map() });
            groups.get(key).addresses.set(
                recipient.emailAddress.toLocaleLowerCase(),
                recipient.emailAddress);
        });
        groups.forEach(group => addEmailSuggestion(
            input,
            `Group: ${group.name}`,
            `${group.addresses.size} email recipient(s)`,
            () => addSelectedRecipients(input, [...group.addresses.values()], group.name)));

        const uniqueRecipients = new Map();
        normalized.forEach(recipient => {
            const key = recipient.emailAddress.toLocaleLowerCase();
            if (!uniqueRecipients.has(key))
                uniqueRecipients.set(key, recipient);
        });
        uniqueRecipients.forEach(recipient => addEmailSuggestion(
            input,
            recipient.displayName
                ? `${recipient.displayName} <${recipient.emailAddress}>`
                : recipient.emailAddress,
            recipient.groupName,
            () => addSelectedRecipients(input, [recipient.emailAddress], null)));

        if (!list.childElementCount)
            renderEmailSuggestionMessage(input, 'No matching email recipients found.');
        else
            showEmailSuggestions(input, list);
    }

    function addEmailSuggestion(input, label, detail, onSelect) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'do-slip-mail-suggestion';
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
        $(`${input.id}Suggestions`).appendChild(button);
        showEmailSuggestions(input, $(`${input.id}Suggestions`));
    }

    function renderEmailSuggestionMessage(input, message) {
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();
        const text = document.createElement('div');
        text.className = 'do-slip-mail-suggestion';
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
            : value.slice(0, separatorIndex)
                .split(/[;,]/)
                .map(address => address.trim())
                .filter(Boolean);
        const recipients = new Map();
        [...precedingRecipients, ...addresses].forEach(address => {
            const normalized = address.trim();
            if (normalized)
                recipients.set(normalized.toLocaleLowerCase(), normalized);
        });
        input.value = recipients.size ? `${[...recipients.values()].join('; ')}; ` : '';
        if (input.id === 'mailTo') {
            const currentAddresses = new Set(recipients.keys());
            for (const address of selectedRecipientGroups.keys()) {
                if (!currentAddresses.has(address))
                    selectedRecipientGroups.delete(address);
            }
            addresses.forEach(address => {
                const normalized = address.trim().toLocaleLowerCase();
                if (!normalized) return;
                if (groupName)
                    selectedRecipientGroups.set(normalized, groupName);
                else
                    selectedRecipientGroups.delete(normalized);
            });
        }
        closeEmailSuggestions();
        input.focus();
    }

    function updateSelectedRecipientGroups() {
        const currentAddresses = new Set(
            splitEmails($('mailTo').value).map(address => address.toLocaleLowerCase()));
        for (const address of selectedRecipientGroups.keys()) {
            if (!currentAddresses.has(address))
                selectedRecipientGroups.delete(address);
        }
    }

    function closeEmailSuggestions() {
        ['mailTo', 'mailCc'].forEach(id => {
            $(`${id}Suggestions`).hidden = true;
            $(id).setAttribute('aria-expanded', 'false');
        });
    }

    function contentTypeFor(format) {
        return format === 'xlsx'
            ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
            : format === 'pdf' ? 'application/pdf' : 'application/msword';
    }

    function blobToBase64(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => resolve(String(reader.result).split(',', 2)[1] || '');
            reader.onerror = () => reject(new Error('Unable to encode an email attachment.'));
            reader.readAsDataURL(blob);
        });
    }

    function decodeFileName(value) {
        const clean = value.replace(/["']/g, '').trim();
        try {
            return decodeURIComponent(clean);
        } catch {
            return clean;
        }
    }

    function showMailError(message) {
        const status = $('mailMessageStatus');
        status.textContent = message;
        status.hidden = false;
    }

    function splitFileName(disposition) {
        const match = /filename\*?=(?:UTF-8''|["']?)([^;"']+)/i.exec(disposition || '');
        return match ? decodeFileName(match[1]) : '';
    }

    function toggleSection(button) {
        const section = button.closest('.do-slip-section');
        const expanded = button.getAttribute('aria-expanded') === 'true';
        button.setAttribute('aria-expanded', String(!expanded));
        section.classList.toggle('collapsed', expanded);
        button.querySelector('.section-arrow').textContent = expanded ? '⌄' : '⌃';
    }

    function formatDate(value) {
        if (!value) return '';
        const date = new Date(value);
        return Number.isNaN(date.getTime())
            ? ''
            : new Intl.DateTimeFormat('en-GB').format(date);
    }

    function formatDateOrText(value) {
        if (!value) return '';
        const date = new Date(value);
        return Number.isNaN(date.getTime()) || !/^\d{4}-\d{2}-\d{2}/.test(String(value))
            ? String(value)
            : new Intl.DateTimeFormat('en-GB').format(date);
    }

    function formatAmount(value) {
        const amount = Number(value);
        return Number.isFinite(amount) ? currency.format(amount) : '';
    }

    function setLoading(visible, message = 'Loading quotation...') {
        $('pageProgress').hidden = !visible;
        $('pageProgressText').textContent = message;
        $('pageProgress').setAttribute('aria-busy', String(visible));
    }

    function showMessage(message, kind) {
        const element = $('pageMessage');
        if (message && window.Swal) {
            element.textContent = '';
            element.hidden = true;
            window.Swal.fire({
                icon: kind === 'success' ? 'success' : 'error',
                title: kind === 'success' ? 'Success' : 'Unable to Complete Action',
                text: message
            });
            return;
        }

        element.textContent = message;
        element.className = `do-slip-message${kind ? ` ${kind}` : ''}`;
        element.hidden = !message;
    }
}());
