(function () {
    'use strict';

    const api = window.SuretyBond;
    const $ = id => document.getElementById(id);
    const params = new URLSearchParams(location.search);
    const quoteId = Number(params.get('quoteId')) || 0;
    const requestedQuotationId = Number(params.get('quotationId')) || 0;
    const emailSearchStates = new Map();
    const emailRecipientCache = new Map();
    const selectedRecipientGroups = new Map();
    let quote = null;
    let msalInitialization = null;

    document.addEventListener('DOMContentLoaded', initialize);

    async function initialize() {
        $('printButton').addEventListener('click', () => window.print());
        $('openMail').addEventListener('click', openMail);
        $('closeMail').addEventListener('click', closeMail);
        $('cancelMail').addEventListener('click', closeMail);
        $('mailOverlay').addEventListener('click', event => {
            if (event.target === $('mailOverlay'))
                closeMail();
        });
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && !$('mailOverlay').hidden)
                closeMail();
        });
        $('emailForm').addEventListener('submit', event => void sendEmail(event));
        $('connectMicrosoft365Button').addEventListener('click', () => void connectMicrosoft365());
        ['mailTo', 'mailCc'].forEach(id => $(id).addEventListener('input', searchEmailRecipients));
        $('mailTo').addEventListener('input', updateSelectedRecipientGroups);
        document.addEventListener('click', event => {
            if (!event.target.closest('.surety-mail-recipient-wrap'))
                closeEmailSuggestions();
        });
        document.querySelectorAll('[data-remove-attachment]').forEach(button => {
            button.addEventListener('click', () => {
                $(`${button.dataset.removeAttachment}Attachment`).hidden = true;
            });
        });
        document.querySelectorAll('[data-export-format]').forEach(button => {
            button.addEventListener('click', () => void exportFile(button.dataset.exportFormat));
        });
        $('documentList').addEventListener('click', event => void downloadDocument(event));
        document.querySelectorAll('.surety-slip-section-head').forEach(button => {
            button.addEventListener('click', () => toggleSection(button));
        });
        if (!quoteId) {
            api.showMessage($('pageMessage'), 'A quotation ID is required.', 'error');
            return;
        }

        api.setLoader(true, 'Loading quotation...');
        try {
            quote = await api.json(quoteApiUrl(quoteId, requestedQuotationId));
            if (requestedQuotationId && requestedQuotationId !== quote.quotationId)
                throw new Error('The quotation reference does not match this Surety Bond quote.');
            updateQuotationUrl();
            if (!['Ready', 'Generated'].includes(quote.status)) {
                api.showMessage($('pageMessage'), 'Complete and save all RFQ fields as Ready before generating documents.', 'error');
                $('backToQuote').href = `/SuretyBond/surety-bond-quotation-form.html?quoteId=${quoteId}&quotationId=${quote.quotationId}`;
                return;
            }
            if (quote.status === 'Ready') {
                await api.request(`/api/surety-bond/quotes/${quoteId}/mark-generated`, {
                    method: 'POST'
                });
                quote = await api.json(quoteApiUrl(quoteId, quote.quotationId));
                if (quote.status !== 'Generated')
                    throw new Error('The RFQ was opened, but its generated status was not updated.');
            }
            $('backToQuote').href = `/SuretyBond/surety-bond-quotation-form.html?quoteId=${quoteId}&quotationId=${quote.quotationId}`;
            $('mailSubject').value = `Request for Quotation - Surety Bond ${quote.quoteNumber}`;
            $('xlsxAttachmentName').textContent = `SuretyBond_${quote.quoteNumber}.xlsx`;
            $('pdfAttachmentName').textContent = `SuretyBond_${quote.quoteNumber}.pdf`;
            renderQuote();
            $('exportActions').hidden = false;
        } catch (error) {
            api.showMessage($('pageMessage'), error.message, 'error');
        } finally {
            api.setLoader(false);
        }
    }

    function updateQuotationUrl() {
        if (!quote)
            return;
        const url = new URL(location.href);
        url.searchParams.set('quoteId', String(quote.quoteId));
        url.searchParams.set('quotationId', String(quote.quotationId));
        history.replaceState(null, '', url);
    }

    function quoteApiUrl(id, quotationId) {
        const query = quotationId ? `?quotationId=${encodeURIComponent(quotationId)}` : '';
        return `/api/surety-bond/quotes/${encodeURIComponent(id)}${query}`;
    }

    function renderQuote() {
        const rows = [
            ['Project Details', quote.projectDetails],
            ['Project Tenor', quote.projectTenor],
            ['Bidding Company', quote.biddingCompany],
            ['Beneficiary', quote.beneficiary],
            ['Beneficiary Address', quote.beneficiaryAddress],
            ['RFP/LOA Details', quote.rfpLoaDetails],
            ['Contract Value', api.formatAmount(quote.contractValue)],
            ['Tender ID', quote.tenderId],
            ['Bond Type', quote.bondType],
            ['Bond Value', api.formatAmount(quote.bondValue)],
            ['Bond Tenor', quote.bondTenor],
            ['Bond Submission Date', api.formatDate(quote.submissionDate)],
            ['Bond Start Date', api.formatDate(quote.startDate)],
            ['Bond End Date', api.formatDate(quote.endDate)]
        ];
        const list = $('quoteDetails');
        list.replaceChildren();
        rows.forEach(([label, value], index) => {
            const row = document.createElement('div');
            row.className = 'surety-slip-rfq-row';
            const number = document.createElement('span');
            number.className = 'surety-slip-rfq-number';
            number.textContent = String(index + 1);
            const term = document.createElement('strong');
            term.textContent = label;
            const description = document.createElement('span');
            description.textContent = value ?? '';
            row.append(number, term, description);
            list.appendChild(row);
        });

        const notes = String(quote.notes || '').trim();
        $('notesSection').hidden = !notes;
        $('slipNotes').textContent = notes;
        $('slipNotes').classList.add('surety-slip-notes');

        const documents = $('documentList');
        documents.replaceChildren();
        if (!quote.documents?.length) {
            const empty = document.createElement('li');
            empty.className = 'surety-help';
            empty.textContent = 'No supporting documents uploaded.';
            documents.appendChild(empty);
        }
        for (const item of quote.documents || []) {
            const row = document.createElement('li');
            const name = document.createElement('span');
            name.textContent = `${displayType(item.documentType)} - ${item.originalFileName}`;
            const download = document.createElement('button');
            download.className = 'surety-button secondary';
            download.type = 'button';
            download.textContent = 'Download';
            download.dataset.documentId = item.documentId;
            row.append(name, download);
            documents.appendChild(row);
        }
    }

    async function exportFile(format) {
        api.setLoader(true, `Generating ${String(format).toUpperCase()}...`);
        try {
            await api.download(`/api/surety-bond/quotes/${quoteId}/export?format=${encodeURIComponent(format)}`);
            api.showMessage($('pageMessage'), 'The document was generated and downloaded.', 'success');
        } catch (error) {
            api.showMessage($('pageMessage'), error.message, 'error');
        } finally {
            api.setLoader(false);
        }
    }

    async function downloadDocument(event) {
        const button = event.target.closest('button[data-document-id]');
        if (!button)
            return;
        api.setLoader(true, 'Downloading document...');
        try {
            await api.download(`/api/surety-bond/quotes/${quoteId}/documents/${button.dataset.documentId}`);
            api.showMessage($('pageMessage'), 'Supporting document downloaded.', 'success');
        } catch (error) {
            api.showMessage($('pageMessage'), error.message, 'error');
        } finally {
            api.setLoader(false);
        }
    }

    async function sendEmail(event) {
        event.preventDefault();
        const formats = ['xlsx', 'pdf']
            .filter(format => !$(`${format}Attachment`).hidden);
        if (formats.length === 0) {
            api.showMessage($('pageMessage'), 'Select at least one email attachment format.', 'error');
            return;
        }
        const to = [...new Set(splitEmails($('mailTo').value))];
        const cc = splitEmails($('mailCc').value);
        const emailPattern = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
        if (!to.length || ![...to, ...cc].every(address => emailPattern.test(address))) {
            api.showMessage($('pageMessage'), 'Enter valid email addresses in To and CC.', 'error');
            return;
        }
        const toSet = new Set(to.map(address => address.toLocaleLowerCase()));
        if (cc.some(address => toSet.has(address.toLocaleLowerCase()))) {
            api.showMessage($('pageMessage'), 'An email address cannot be included in both To and CC.', 'error');
            return;
        }
        if (!$('mailSubject').value.trim()) {
            api.showMessage($('pageMessage'), 'Subject is required.', 'error');
            return;
        }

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

        $('sendEmail').disabled = true;
        $('sendEmail').textContent = 'Sending Mail...';
        api.setLoader(true, 'Preparing and sending email...');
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
                (sum, file) => sum + Math.floor(file.contentBytes.length * 3 / 4),
                0);
            if (totalBytes > 2.5 * 1024 * 1024)
                throw new Error('Attachments exceed 2.5 MB. A Microsoft Graph upload-session flow is required.');
            async function sendGraphMessage(toAddresses, ccAddresses, subject, body) {
                const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify({
                        message: {
                            subject,
                            body: { contentType: 'Text', content: body },
                            toRecipients: toAddresses.map(address => ({ emailAddress: { address } })),
                            ccRecipients: ccAddresses.map(address => ({ emailAddress: { address } })),
                            attachments
                        },
                        saveToSentItems: true
                    })
                });
                if (!response.ok) {
                    const detail = (await response.text()).slice(0, 700);
                    throw new Error(`Microsoft Graph sendMail failed (${response.status}): ${detail}`);
                }
            }

            for (const delivery of deliveries)
                await sendGraphMessage(
                    delivery.addresses, cc, $('mailSubject').value.trim(), $('mailMessage').value);

            if (cc.length) {
                const summaryBody =
                    `${$('mailMessage').value.trim()}\n\nTo Recipients Summary:\n${to.join('\n')}`;
                await sendGraphMessage(
                    cc, [], `${$('mailSubject').value.trim()} — To Recipients Summary`, summaryBody);
            }

            closeMail();
            api.showMessage(
                $('pageMessage'),
                `Surety Bond RFQ email sent in ${deliveries.length} group/individual message(s)` +
                (cc.length ? ', with a separate To-recipient summary sent to CC.' : '.'),
                'success');
        } catch (error) {
            api.showMessage($('pageMessage'), error.message, 'error');
        } finally {
            $('sendEmail').disabled = false;
            $('sendEmail').textContent = 'Send Mail';
            api.setLoader(false);
        }
    }

    async function connectMicrosoft365() {
        const button = $('connectMicrosoft365Button');
        button.disabled = true;
        button.textContent = 'Connecting...';
        api.setLoader(true, 'Connecting to Microsoft 365...');
        try {
            await getMicrosoftAccessToken();
            button.textContent = 'Microsoft 365 Connected';
            api.showMessage($('pageMessage'), 'Microsoft 365 connected. You can now send the Surety Bond RFQ by email.', 'success');
        } catch (error) {
            button.textContent = 'Connect Microsoft 365';
            api.showMessage($('pageMessage'), error.message || 'Unable to connect Microsoft 365.', 'error');
        } finally {
            button.disabled = false;
            api.setLoader(false);
        }
    }

    async function getMicrosoftAccessToken() {
        const msal = await resolveMsalInstance();
        let account = msal.getActiveAccount() || msal.getAllAccounts()[0] || null;
        if (!account) {
            const result = await msal.loginPopup({ scopes: ['User.Read', 'Mail.Send'] });
            account = result.account;
            if (account)
                msal.setActiveAccount(account);
        }
        if (!account)
            throw new Error('Microsoft 365 sign-in was not completed.');
        try {
            const result = await msal.acquireTokenSilent({ account, scopes: ['User.Read', 'Mail.Send'] });
            if (result?.accessToken)
                return result.accessToken;
        } catch {
            const result = await msal.acquireTokenPopup({ account, scopes: ['User.Read', 'Mail.Send'] });
            if (result?.accessToken)
                return result.accessToken;
            throw new Error('Unable to obtain a Microsoft Graph access token.');
        }
        throw new Error('Unable to obtain a Microsoft Graph access token.');
    }

    async function resolveMsalInstance() {
        if (window.msalInstance?.getAllAccounts)
            return window.msalInstance;
        if (!msalInitialization) {
            msalInitialization = (async () => {
                if (!window.msal?.PublicClientApplication)
                    throw new Error('Microsoft sign-in library is unavailable. Reload the page and try again.');
                const config = window.OutlookGraphConfig;
                if (!config?.clientId || !config?.tenantId)
                    throw new Error('Microsoft 365 configuration is unavailable.');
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

    async function fetchExport(format) {
        const response = await api.request(
            `/api/surety-bond/quotes/${quoteId}/export?format=${encodeURIComponent(format)}`);
        const blob = await response.blob();
        if (!blob.size)
            throw new Error(`The ${format.toUpperCase()} attachment is empty.`);
        const disposition = response.headers.get('Content-Disposition') || '';
        const match = /filename\*?=(?:UTF-8''|["']?)([^;"']+)/i.exec(disposition);
        const name = match
            ? decodeURIComponent(match[1].replace(/["']/g, '').trim())
            : `SuretyBond_${quote.quoteNumber}.${format}`;
        return { format, blob, name };
    }

    function contentTypeFor(format) {
        return format === 'xlsx'
            ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
            : format === 'pdf' ? 'application/pdf' : 'application/msword';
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
                const recipients = await api.json(
                    `/api/surety-bond/email-recipients?searchTerm=${encodeURIComponent(searchTerm)}`,
                    { signal: state.controller.signal });
                if (input.value.split(/[;,]/).pop().trim().toLocaleLowerCase() !== cacheKey)
                    return;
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
            if (!key || !key.includes(searchTerm.toLocaleLowerCase()))
                return;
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
        button.className = 'surety-mail-suggestion';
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
        text.className = 'surety-mail-suggestion';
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
                if (!normalized)
                    return;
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

    function blobToBase64(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => resolve(reader.result.substring(reader.result.indexOf(',') + 1));
            reader.onerror = () => reject(new Error('Unable to read email attachment.'));
            reader.readAsDataURL(blob);
        });
    }

    function openMail() {
        ['xlsx', 'pdf'].forEach(format => {
            $(`${format}Attachment`).hidden = false;
        });
        $('mailMessageStatus').hidden = true;
        $('mailMessageStatus').textContent = '';
        $('mailOverlay').hidden = false;
        $('mailTo').focus();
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

    function toggleSection(button) {
        const section = button.closest('.surety-slip-section');
        const content = $(button.getAttribute('aria-controls'));
        const expanded = button.getAttribute('aria-expanded') === 'true';
        button.setAttribute('aria-expanded', String(!expanded));
        section.classList.toggle('expanded', !expanded);
        section.classList.toggle('collapsed', expanded);
        content.hidden = expanded;
    }

    function displayType(value) {
        return ({
            TenderDetails: 'Tender details',
            Corrigendum: 'Corrigendum',
            DraftBondWording: 'Draft bond wording',
            NFA: 'NFA'
        })[value] || value;
    }
})();
