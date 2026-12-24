(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const params = new URLSearchParams(window.location.search);
    const quoteId = Number(params.get('quoteId') || 0);
    const quotationId = Number(params.get('quotationId') || 0);
    const recipientSearch = new Map();
    const recipientCache = new Map();
    const selectedRecipientGroups = new Map();
    let quote = null;
    let msalInitialization = null;
    let exporting = false;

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
        $('connectMicrosoft365Button').addEventListener('click', () => void connectMicrosoft365());
        ['mailTo', 'mailCc'].forEach(id => $(id).addEventListener('input', event => {
            if (id === 'mailTo') updateSelectedRecipientGroups();
            searchRecipients(event);
        }));
        document.addEventListener('click', event => {
            if (!event.target.closest('.cyber-recipient-wrap')) closeRecipientSuggestions();
        });
        document.querySelectorAll('[data-export-format]').forEach(button => {
            button.addEventListener('click', () => void exportSlip(button));
        });
        document.querySelectorAll('.cyber-slip-section-head').forEach(button => {
            button.addEventListener('click', () => toggleSection(button));
        });

        if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
            !Number.isSafeInteger(quotationId) || quotationId <= 0) {
            showMessage('A valid quoteId and quotationId are required to generate the Cyber RFQ.', 'error');
            setLoading(false);
            return;
        }

        const calculationUrl = new URL('cyber-calc.html', window.location.href);
        calculationUrl.searchParams.set('quoteId', String(quoteId));
        calculationUrl.searchParams.set('quotationId', String(quotationId));
        const locationId = getSelectedLocationId();
        if (locationId) calculationUrl.searchParams.set('locationId', locationId);
        $('backToQuote').href = calculationUrl.href;

        setLoading(true, 'Loading quotation and Cyber policy details...');
        try {
            const [loadedQuote, options, insurers] = await Promise.all([
                request(`/api/cyber/quotations/${quoteId}/${quotationId}`),
                request('/api/cyber/lookups/options'),
                request('/api/common/insurance-companies')
            ]);
            if (Number(loadedQuote.quoteId) !== quoteId ||
                Number(loadedQuote.quotationId) !== quotationId)
                throw new Error('The quotation reference does not match the requested Cyber quotation.');
            if (loadedQuote.status !== 'Generated')
                throw new Error('Save the quotation and select Generate Slip before opening the RFQ page.');

            const companyList = Array.isArray(insurers) ? insurers : insurers && insurers.data;
            const optionList = Array.isArray(options) ? options : options && options.data;
            if (!Array.isArray(companyList))
                throw new Error('The insurance company lookup returned an unexpected response.');
            if (!Array.isArray(optionList))
                throw new Error('The Cyber option catalog returned an unexpected response.');
            const insurer = companyList.find(item =>
                Number(item.id ?? item.Id) === Number(loadedQuote.insuranceCompanyId));
            if (!insurer)
                throw new Error('The quotation insurance company is no longer available.');

            quote = loadedQuote;
            document.title = `Cyber RFQ - ${quote.quoteNumber}`;
            $('slipSubtitle').textContent = `Review quotation ${quote.quoteNumber} and prepare the RFQ pack.`;
            $('mailSubject').value = `Request for Quotation - Cyber Protector ${quote.quoteNumber}`;
            renderMailAttachments();
            renderQuote(insurer.companyName ?? insurer.CompanyName, optionList);
            $('clientSection').hidden = false;
            $('insuredSection').hidden = false;
            updateSectionNumbers();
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
        const headers = new Headers(options.headers || {});
        if (token) headers.set('Authorization', 'Bearer ' + token);
        const locationId = getSelectedLocationId();
        if (locationId) headers.set('X-Location-Id', locationId);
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
                console.warn('Unable to parse the Cyber API error response.', error);
            }
            throw new Error(message);
        }
        if (response.status === 204) return null;
        return response.json();
    }

    function getSelectedLocationId() {
        const loginType = sessionStorage.getItem('loginType') ||
            sessionStorage.getItem('TempLoginType') || '';
        const assignedLocationId = sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') || '';
        if (loginType === '1' && assignedLocationId === '1') {
            const pageLocationId = params.get('locationId');
            if (pageLocationId) return pageLocationId;
        }
        return assignedLocationId;
    }

    function renderQuote(insuranceCompanyName, options) {
        const period = `${formatDate(quote.inceptionDate)} to ${formatDate(quote.expiryDate)}`;
        renderRows('clientContent', [
            ['Quote Number', quote.quoteNumber],
            ['Insured Name', quote.insuredName],
            ['Address of Insured', quote.insuredAddress],
            ['Email Address', quote.emailAddress],
            ['Mobile Number', quote.mobileNumber],
            ['Insurance Company', insuranceCompanyName],
            ['Policy Period', period],
            ['Retroactive Date', formatDate(quote.retroactiveDate)]
        ]);
        renderRows('insuredContent', [
            ['Business Activity of Insured', quote.businessActivity],
            ['Territory', quote.territory],
            ['Jurisdiction', quote.jurisdiction],
            ['Turnover', quote.turnover],
            ['Trigger', quote.trigger],
            ['Defence', quote.defence],
            ['Limit of Liability (Sum Insured) AoA:Aoy::1:1', quote.limitOfLiability],
            ['Claims', quote.claims]
        ]);
        if (quote.grossPremiumPayable != null) {
            const grossPremium = Number(quote.grossPremiumPayable);
            appendRows('insuredContent', [[
                'Gross Premium Payable',
                Number.isFinite(grossPremium) ? grossPremium.toFixed(2) : '—'
            ]]);
        }

        const selections = new Map((quote.options || []).map(selection =>
            [Number(selection.optionId), selection]));
        renderOptionRows('deductiblesContent', options, selections, 'Deductible');
        renderOptionRows('mainSectionsContent', options, selections, 'MainSection');
        renderOptionRows('coveragesContent', options, selections, 'Coverage');
        renderOptionRows('requirementsContent', options, selections, 'CyberRequirement');

        const documents = $('documentsContent');
        documents.replaceChildren();
        if (quote.revenueFileName) {
            $('documentsSection').hidden = false;
            const row = document.createElement('div');
            row.className = 'cyber-slip-document-row';
            const name = document.createElement('span');
            name.textContent = `Revenue / Turnover Schedule - ${quote.revenueFileName}`;
            const download = document.createElement('button');
            download.className = 'cyber-slip-button secondary';
            download.type = 'button';
            download.textContent = 'Download';
            download.addEventListener('click', () => void downloadRevenueSchedule(download));
            row.append(name, download);
            documents.appendChild(row);
        } else $('documentsSection').hidden = true;

        const notes = String(quote.notes || '').trim();
        $('notesSection').hidden = !notes;
        $('notesContent').textContent = notes;
        updateSectionNumbers();
    }

    function renderRows(containerId, rows) {
        const container = $(containerId);
        container.replaceChildren();
        appendRows(container, rows);
    }

    function appendRows(containerOrId, rows) {
        const container = typeof containerOrId === 'string' ? $(containerOrId) : containerOrId;
        rows.forEach(([label, rawValue]) => {
            const row = document.createElement('div');
            row.className = 'cyber-slip-row';
            const number = document.createElement('span');
            number.className = 'cyber-slip-row-number';
            number.textContent = String(container.children.length + 1);
            const heading = document.createElement('strong');
            heading.textContent = label;
            const value = document.createElement('span');
            value.textContent = rawValue == null || String(rawValue).trim() === ''
                ? '—'
                : String(rawValue);
            row.append(number, heading, value);
            container.appendChild(row);
        });
    }

    function renderOptionRows(containerId, options, selections, category) {
        const rows = options
            .filter(option => option.category === category)
            .sort((left, right) => left.displayOrder - right.displayOrder)
            .map(option => {
                const selection = selections.get(Number(option.optionId));
                const selected = Boolean(selection && selection.selected);
                if (!selected) return null;
                if (category === 'CyberRequirement') return humanizeRequirement(option.name);
                return [option.name, String(selection.response || '').trim() || 'Selected'];
            })
            .filter(Boolean);
        if (category === 'CyberRequirement') {
            const container = $(containerId);
            container.replaceChildren();
            const list = document.createElement('ul');
            list.className = 'cyber-slip-requirements-list';
            rows.forEach(({ title, description }) => {
                const item = document.createElement('li');
                const heading = document.createElement('strong');
                heading.textContent = title;
                item.appendChild(heading);
                if (description) {
                    const detail = document.createElement('span');
                    detail.textContent = description;
                    item.appendChild(detail);
                }
                list.appendChild(item);
            });
            container.appendChild(list);
        } else {
            renderRows(containerId, rows);
        }
        const section = $(containerId).closest('.cyber-slip-section');
        if (section) section.hidden = rows.length === 0;
        updateSectionNumbers();
    }

    function humanizeRequirement(rawName) {
        const [rawTitle, ...rawDescription] = String(rawName || '').split(/\s+-\s+/, 2);
        const acronyms = new Set(['AOG', 'CEO', 'CFO', 'COO', 'GDPR', 'IT', 'ICT', 'ITC']);
        const toReadableText = (text, capitalizeFirst) => {
            const readable = text.toLocaleLowerCase().replace(/\b[a-z]+\b/g, word =>
                acronyms.has(word.toLocaleUpperCase())
                    ? word.toLocaleUpperCase()
                    : word);
            return capitalizeFirst
                ? readable.charAt(0).toLocaleUpperCase() + readable.slice(1)
                : readable;
        };
        const title = toReadableText(rawTitle.trim(), true);
        const description = toReadableText(rawDescription.join(' - ').trim(), true);
        return { title, description };
    }

    function updateSectionNumbers() {
        document.querySelectorAll('.cyber-slip-section:not([hidden]) .cyber-slip-section-head b')
            .forEach((number, index) => {
                number.textContent = String(index + 1);
            });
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
            row.className = 'cyber-mail-attachment-row';

            const icon = document.createElement('span');
            icon.className = 'cyber-mail-attachment-icon';
            icon.setAttribute('aria-hidden', 'true');
            icon.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M21.4 11.1 12.2 20.3a6 6 0 0 1-8.5-8.5l9.2-9.2a4 4 0 0 1 5.7 5.7l-9.2 9.2a2 2 0 0 1-2.8-2.8l8.5-8.5"/></svg>';

            const name = document.createElement('span');
            name.className = 'cyber-mail-attachment-name';
            name.textContent = `Cyber_${quote.quoteNumber}.${item.format}`;

            const remove = document.createElement('button');
            remove.className = 'cyber-mail-attachment-remove';
            remove.type = 'button';
            remove.dataset.attachmentCheckbox = item.checkboxId;
            remove.setAttribute('aria-label', `Remove ${item.label} attachment`);
            remove.textContent = '\u00D7';

            row.append(icon, name, remove);
            container.appendChild(row);
        });

        if (attachments.length === 0) {
            const empty = document.createElement('div');
            empty.className = 'cyber-mail-attachment-empty';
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

    async function exportSlip(button) {
        if (exporting || !quote) return;
        exporting = true;
        const format = button.dataset.exportFormat;
        document.querySelectorAll('[data-export-format]').forEach(item => {
            item.disabled = true;
        });
        setLoading(true, `Generating ${format.toUpperCase()} RFQ...`);
        try {
            const file = await fetchExport(format);
            downloadBlob(file.blob, file.name);
            showMessage(`${format.toUpperCase()} RFQ downloaded successfully.`, 'success', false);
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

    async function fetchExport(format) {
        const response = await authorizedFetch(
            `/api/cyber/quotations/${quoteId}/${quotationId}/export?format=${encodeURIComponent(format)}`);
        if (!response.ok) throw await responseError(response, `Unable to prepare ${format.toUpperCase()} RFQ`);
        const blob = await response.blob();
        if (!blob.size) throw new Error(`The ${format.toUpperCase()} RFQ file is empty.`);
        return {
            format,
            blob,
            name: fileNameFromResponse(response) || `Cyber_${quote.quoteNumber}.${format}`
        };
    }

    async function downloadRevenueSchedule(button) {
        button.disabled = true;
        setLoading(true, 'Downloading revenue schedule...');
        try {
            const response = await authorizedFetch(
                `/api/cyber/quotations/${quoteId}/${quotationId}/revenue-schedule`);
            if (!response.ok) throw await responseError(response, 'Unable to download revenue schedule');
            downloadBlob(await response.blob(), fileNameFromResponse(response) || quote.revenueFileName);
        } catch (error) {
            showMessage(error.message, 'error');
        } finally {
            button.disabled = false;
            setLoading(false);
        }
    }

    async function authorizedFetch(url, options = {}) {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const headers = new Headers(options.headers || {});
        if (token) headers.set('Authorization', 'Bearer ' + token);
        const response = await fetch(url, { ...options, headers });
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        return response;
    }

    async function responseError(response, action) {
        let message = `${action} (${response.status}).`;
        try {
            const problem = await response.json();
            message = problem.message || problem.title || message;
        } catch (error) {
            console.warn('Unable to parse the Cyber API error response.', error);
        }
        return new Error(message);
    }

    function fileNameFromResponse(response) {
        const disposition = response.headers.get('Content-Disposition') || '';
        const match = /filename\*?=(?:UTF-8''|["']?)([^;"']+)/i.exec(disposition);
        if (!match) return '';
        return decodeURIComponent(match[1].replace(/["']/g, '').trim());
    }

    function downloadBlob(blob, name) {
        const objectUrl = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = objectUrl;
        link.download = name;
        document.body.appendChild(link);
        link.click();
        link.remove();
        window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
    }

    function closeMail() {
        recipientSearch.forEach(state => {
            window.clearTimeout(state.timer);
            state.controller?.abort();
        });
        recipientSearch.clear();
        closeRecipientSuggestions();
        $('mailOverlay').hidden = true;
    }

    function searchRecipients(event) {
        const input = event.currentTarget;
        const list = $(`${input.id}Suggestions`);
        const state = recipientSearch.get(input.id) || {};
        window.clearTimeout(state.timer);
        state.controller?.abort();
        const term = input.value.split(/[;,]/).pop().trim();
        list.replaceChildren();
        list.hidden = true;
        input.setAttribute('aria-expanded', 'false');
        if (term.length < 2) return;

        const cacheKey = term.toLocaleLowerCase();
        if (recipientCache.has(cacheKey)) {
            renderRecipientSuggestions(input, recipientCache.get(cacheKey), term);
            return;
        }

        state.timer = window.setTimeout(async () => {
            state.controller = new AbortController();
            try {
                const recipients = await request(
                    `/api/cyber/email-recipients?searchTerm=${encodeURIComponent(term)}`,
                    { signal: state.controller.signal });
                if (input.value.split(/[;,]/).pop().trim().toLocaleLowerCase() !== cacheKey)
                    return;
                if (!Array.isArray(recipients))
                    throw new Error('The email recipient lookup returned an unexpected response.');
                recipientCache.set(cacheKey, recipients);
                renderRecipientSuggestions(input, recipients, term);
            } catch (error) {
                if (error.name !== 'AbortError')
                    renderRecipientSuggestionMessage(input, error.message);
            }
        }, 350);
        recipientSearch.set(input.id, state);
    }

    function renderRecipientSuggestions(input, recipients, term) {
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();
        const normalized = recipients.map(item => ({
            email: item.emailAddress ?? item.EmailAddress ?? '',
            group: item.groupName ?? item.GroupName ?? '',
            display: item.displayName ?? item.DisplayName ?? ''
        })).filter(item => item.email);
        const groups = new Map();
        normalized.forEach(item => {
            const key = item.group.trim().toLocaleLowerCase();
            if (!key || !key.includes(term.toLocaleLowerCase())) return;
            if (!groups.has(key)) groups.set(key, { name: item.group, emails: new Map() });
            groups.get(key).emails.set(item.email.toLocaleLowerCase(), item.email);
        });
        groups.forEach(group => addRecipientSuggestion(
            input, `Group: ${group.name}`, `${group.emails.size} recipient(s)`,
            () => addRecipients(input, [...group.emails.values()], group.name)));

        const unique = new Map();
        normalized.forEach(item => {
            const key = item.email.toLocaleLowerCase();
            if (!unique.has(key)) unique.set(key, item);
        });
        unique.forEach(item => addRecipientSuggestion(
            input,
            item.display ? `${item.display} <${item.email}>` : item.email,
            item.group,
            () => addRecipients(input, [item.email])));
        if (!list.childElementCount)
            renderRecipientSuggestionMessage(input, 'No matching email recipients found.');
    }

    function addRecipientSuggestion(input, title, detail, onSelect) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'cyber-recipient-suggestion';
        button.setAttribute('role', 'option');
        const strong = document.createElement('strong');
        strong.textContent = title;
        button.appendChild(strong);
        if (detail) {
            const small = document.createElement('small');
            small.textContent = detail;
            button.appendChild(small);
        }
        button.addEventListener('click', onSelect);
        $(`${input.id}Suggestions`).appendChild(button);
        showRecipientSuggestions(input);
    }

    function renderRecipientSuggestionMessage(input, message) {
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();
        const item = document.createElement('div');
        item.className = 'cyber-recipient-suggestion';
        item.textContent = message;
        list.appendChild(item);
        showRecipientSuggestions(input);
    }

    function showRecipientSuggestions(input) {
        $(`${input.id}Suggestions`).hidden = false;
        input.setAttribute('aria-expanded', 'true');
    }

    function addRecipients(input, addresses, groupName = null) {
        const value = input.value;
        const separator = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
        const existing = separator < 0
            ? []
            : value.slice(0, separator).split(/[;,]/).map(item => item.trim()).filter(Boolean);
        const unique = new Map();
        [...existing, ...addresses].forEach(address => {
            unique.set(address.toLocaleLowerCase(), address);
        });
        input.value = unique.size ? `${[...unique.values()].join('; ')}; ` : '';
        if (input.id === 'mailTo') {
            for (const address of selectedRecipientGroups.keys()) {
                if (!unique.has(address))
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
        closeRecipientSuggestions();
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

    function closeRecipientSuggestions() {
        ['mailTo', 'mailCc'].forEach(id => {
            const input = $(id);
            const list = $(`${id}Suggestions`);
            if (list) list.hidden = true;
            if (input) input.setAttribute('aria-expanded', 'false');
        });
    }

    async function connectMicrosoft365() {
        const button = $('connectMicrosoft365Button');
        button.disabled = true;
        button.textContent = 'Connecting...';
        setLoading(true, 'Connecting to Microsoft 365...');
        try {
            await getMicrosoftAccessToken();
            button.textContent = 'Microsoft 365 Connected';
            showMessage('Microsoft 365 connected. You can now send the Cyber RFQ by email.', 'success');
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
            const login = await msal.loginPopup({ scopes: ['User.Read', 'Mail.Send'] });
            account = login.account;
            if (account) msal.setActiveAccount(account);
        }
        if (!account) throw new Error('Microsoft 365 sign-in was not completed.');
        try {
            const result = await msal.acquireTokenSilent({ account, scopes: ['User.Read', 'Mail.Send'] });
            if (result && result.accessToken) return result.accessToken;
        } catch (error) {
            const result = await msal.acquireTokenPopup({ account, scopes: ['User.Read', 'Mail.Send'] });
            if (result && result.accessToken) return result.accessToken;
            throw new Error('Unable to obtain a Microsoft Graph access token.');
        }
        throw new Error('Unable to obtain a Microsoft Graph access token.');
    }

    async function resolveMsalInstance() {
        if (window.msalInstance && window.msalInstance.getAllAccounts)
            return window.msalInstance;
        if (!msalInitialization) {
            msalInitialization = (async () => {
                if (!window.msal || !window.msal.PublicClientApplication)
                    throw new Error('Microsoft sign-in library is unavailable. Reload the page and try again.');
                const config = window.OutlookGraphConfig;
                if (!config || !config.clientId || !config.tenantId)
                    throw new Error('Microsoft 365 configuration is unavailable.');
                if (!['http:', 'https:'].includes(window.location.protocol))
                    throw new Error('Microsoft 365 sign-in requires the application to be opened through HTTP(S).');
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
        const to = uniqueEmails(splitEmails($('mailTo').value));
        const cc = uniqueEmails(splitEmails($('mailCc').value));
        const subject = $('mailSubject').value.trim();
        const body = $('mailMessage').value.trim();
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
            if (!groupName) {
                individualRecipients.push(address);
                return;
            }
            const key = groupName.toLocaleLowerCase();
            if (!groupedRecipients.has(key))
            // groupedRecipients.set(key, []);
                groupedRecipients.set(key, { addresses: [] });
            groupedRecipients.get(key).addresses.push(address);
        });
        const deliveries = [
            // ...[...groupedRecipients.values()].map(addresses => ({ addresses })),
            ...groupedRecipients.values(),
            ...individualRecipients.map(address => ({ addresses: [address] }))
        ];
        const totalDeliveries = deliveries.length + (cc.length ? 1 : 0);
        let sentDeliveries = 0;

        const button = $('sendEmail');
        button.disabled = true;
        button.textContent = 'Sending Mail...';
        setLoading(true, 'Preparing and sending Cyber RFQ...');
        try {
            const accessToken = await getMicrosoftAccessToken();
            const files = await Promise.all(formats.map(fetchExport));
            const attachments = await Promise.all(files.map(async file => ({
                '@odata.type': '#microsoft.graph.fileAttachment',
                name: file.name,
                contentType: file.blob.type || contentTypeFor(file.format),
                contentBytes: await blobToBase64(file.blob)
            })));
            const size = attachments.reduce(
                (total, item) => total + Math.floor(item.contentBytes.length * 3 / 4), 0);
            if (size > 2.5 * 1024 * 1024)
                throw new Error('The selected attachments exceed 2.5 MB. Reduce the attachment size and try again.');

            async function sendGraphMessage(toAddresses, ccAddresses, mailSubject, mailBody) {
                const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify({
                        message: {
                            subject: mailSubject,
                            body: { contentType: 'Text', content: mailBody },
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

            for (const delivery of deliveries) {
                await sendGraphMessage(delivery.addresses, cc, subject, body);
                sentDeliveries++;
            }
            if (cc.length) {
                const summaryBody = `${body}\n\nTo Recipients Summary:\n${to.join('\n')}`;
                await sendGraphMessage(cc, [], `${subject} - To Recipients Summary`, summaryBody);
                sentDeliveries++;
            }
            closeMail();
            showMessage(
                `Cyber RFQ email sent in ${deliveries.length} group/individual message(s)` +
                (cc.length ? ', with a separate To-recipient summary sent to CC.' : '.'),
                'success');
        } catch (error) {
            const detail = error.message || 'Unable to send the Cyber RFQ email.';
            const message = sentDeliveries
                ? `Email delivery was partially completed (${sentDeliveries} of ${totalDeliveries} messages sent). ${detail} Review recipients before retrying to avoid duplicate emails.`
                : detail;
            showMailError(message);
        } finally {
            button.disabled = false;
            button.textContent = 'Send Mail';
            setLoading(false);
        }
    }

    function splitEmails(value) {
        return value.trim().replace(/[;,]\s*$/, '').split(/[;,]/)
            .map(address => address.trim()).filter(Boolean);
    }

    function uniqueEmails(addresses) {
        const unique = new Map();
        addresses.forEach(address => {
            const normalized = address.toLocaleLowerCase();
            if (!unique.has(normalized)) unique.set(normalized, address);
        });
        return [...unique.values()];
    }

    function contentTypeFor(format) {
        return {
            xlsx: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
            doc: 'application/msword',
            pdf: 'application/pdf'
        }[format] || 'application/octet-stream';
    }

    function blobToBase64(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => resolve(String(reader.result).split(',')[1] || '');
            reader.onerror = () => reject(new Error('Unable to prepare an email attachment.'));
            reader.readAsDataURL(blob);
        });
    }

    function formatDate(value) {
        if (!value) return '—';
        const date = new Date(value);
        return Number.isNaN(date.getTime()) ? String(value) : date.toLocaleDateString();
    }

    function toggleSection(button) {
        const section = button.closest('.cyber-slip-section');
        const expanded = button.getAttribute('aria-expanded') === 'true';
        button.setAttribute('aria-expanded', String(!expanded));
        section.classList.toggle('collapsed', expanded);
    }

    function setLoading(visible, message) {
        $('pageProgress').hidden = !visible;
        if (message) $('pageProgressText').textContent = message;
    }

    function showMailError(message) {
        const element = $('mailMessageStatus');
        element.textContent = message;
        element.hidden = false;
        element.className = 'cyber-mail-status error';
    }

    function showMessage(message, kind, showInline = true) {
        const element = $('pageMessage');
        element.textContent = message;
        element.className = `cyber-slip-message${kind ? ` ${kind}` : ''}`;
        element.hidden = !message || !showInline;
        if (message && window.Swal) {
            window.Swal.fire({
                icon: kind === 'success' ? 'success' : 'error',
                title: kind === 'success' ? 'Success' : 'Unable to Complete Action',
                text: message
            });
        }
    }
}());
