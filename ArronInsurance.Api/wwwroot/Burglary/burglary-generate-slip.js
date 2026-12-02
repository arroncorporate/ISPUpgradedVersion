(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const params = new URLSearchParams(window.location.search);
    const quoteId = Number(params.get('quoteId') || params.get('QuoteId') || 0);
    const quotationId = Number(params.get('quotationId') || params.get('QuotationId') || 0);
    const selectedLocationId = params.get('locationId');
    const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
    const recipientSearches = new Map();
    const recipientCache = new Map();
    const selectedRecipientGroups = new Map();
    const currency = new Intl.NumberFormat('en-IN', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });
    let quoteNumber = '';
    let msalInstance = null;

    document.addEventListener('DOMContentLoaded', initialize);

    async function initialize() {
        if (!loginId || !sessionStorage.getItem('authToken')) {
            window.location.replace('/AdminLogin.html');
            return;
        }
        if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
            !Number.isSafeInteger(quotationId) || quotationId <= 0) {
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
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
        });
        $('backToQuote').href =
            `/Burglary/burglary-calc.html?quoteId=${encodeURIComponent(quoteId)}` +
            `&quotationId=${encodeURIComponent(quotationId)}` +
            (selectedLocationId ? `&locationId=${encodeURIComponent(selectedLocationId)}` : '');

        bindActions();
        try {
            showMessage('Loading quotation slip...', true);
            const quote = await requestJson(
                `/api/burglary/quotations/${encodeURIComponent(quoteId)}/${encodeURIComponent(quotationId)}`);
            renderQuote(quote);
            $('slipActions').hidden = false;
            clearMessage();
            try {
                await requestJson(
                    `/api/burglary/slips/${encodeURIComponent(quoteId)}/${encodeURIComponent(quotationId)}/mark-generated`,
                    { method: 'POST' });
            } catch (error) {
                showMessage(`Slip loaded, but its generated status could not be recorded: ${error.message}`, false);
            }
        } catch (error) {
            showMessage(error.message, false);
        }
    }

    function bindActions() {
        $('exportExcel').addEventListener('click', () => void exportDocument('xlsx'));
        $('exportWord').addEventListener('click', () => void exportDocument('doc'));
        $('exportPdf').addEventListener('click', () => void exportDocument('pdf'));
        $('printSlip').addEventListener('click', () => window.print());
        $('connectMicrosoft365Button').addEventListener('click', () => void connectMicrosoft365());
        $('openMail').addEventListener('click', openMail);
        $('closeMail').addEventListener('click', closeMail);
        $('cancelMail').addEventListener('click', closeMail);
        $('mailOverlay').addEventListener('click', event => {
            if (event.target === $('mailOverlay'))
                closeMail();
        });
        ['mailTo', 'mailCc'].forEach(id => $(id).addEventListener('input', searchEmailRecipients));
        $('mailForm').addEventListener('submit', event => {
            event.preventDefault();
            void sendMail();
        });
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && !$('mailDialog').hidden) closeMail();
        });
        document.querySelectorAll('.cgl-slip-section-head').forEach(button => {
            button.addEventListener('click', () => {
                const section = button.closest('.cgl-slip-section');
                const expanded = button.getAttribute('aria-expanded') === 'true';
                button.setAttribute('aria-expanded', String(!expanded));
                section.classList.toggle('collapsed', expanded);
                section.querySelector('.cgl-slip-section-content').hidden = expanded;
            });
        });
    }

    function renderQuote(quote) {
        quoteNumber = String(readProp(quote, 'quoteNumber') || '').trim();
        $('mailSubject').value = `Burglary Quotation${quoteNumber ? ` - ${quoteNumber}` : ''}`;
        $('excelAttachmentName').textContent =
            `Burglary_Quotation_${quoteNumber || quoteId}.xlsx`;
        $('pdfAttachmentName').textContent =
            `Burglary_Quotation_${quoteNumber || quoteId}.pdf`;
        $('mailMessage').value =
            'Dear Sir/Madam,\n\nPlease find attached the Burglary insurance quotation for your review.\n\n' +
            'Please share your quotation and terms at your earliest convenience.\n\nRegards,\nAdani Insurance';
        const details = [
            ['Quote Number', readProp(quote, 'quoteNumber')],
            ['Listed Entity', readProp(quote, 'entityName')],
            ['Name of Insured', readProp(quote, 'insuredName')],
            ['Insurance Company', readProp(quote, 'insuranceCompanyName')],
            ['Policy Period', `${formatDate(readProp(quote, 'inceptionDate'))} to ${formatDate(readProp(quote, 'expiryDate'))}`],
            ['Occupancy', readProp(quote, 'occupancy')],
            ['Sum Insured (Rs.)', formatAmount(readProp(quote, 'sumInsured'))],
            ['Premium Payable', formatAmount(readProp(quote, 'premiumPayable'))]
        ];
        renderDetails(details);
        renderLocations(readProp(quote, 'locations') || []);

        renderClauses(readProp(quote, 'clauses') || []);
        renderRows('conditionsSection', 'conditionsContent', readProp(quote, 'conditions') || [],
            row => readProp(row, 'text'), 'No conditions are recorded for this quotation.');
        const excessRows = [];
        if (readProp(quote, 'normalExcessEnabled'))
            excessRows.push(['Normal Excess', readProp(quote, 'normalExcess')]);
        if (readProp(quote, 'theftExcessEnabled'))
            excessRows.push(['Theft Excess', readProp(quote, 'theftExcess')]);
        renderDetailSection('excessSection', 'excessContent', excessRows,
            'No excess or deductible is recorded for this quotation.');
        renderRows('hypothecationSection', 'hypothecationContent',
            readProp(quote, 'hypothecations') || [], row => readProp(row, 'text'),
            'No hypothecation is recorded for this quotation.');

        const notes = String(readProp(quote, 'notes') || '').trim();
        renderDetailSection('notesSection', 'notesContent',
            notes ? [['Notes', notes]] : [], 'No notes recorded for this quotation.');
        document.title = `Burglary Quotation ${readProp(quote, 'quoteNumber')} - Generate Slip`;
    }

    function renderRows(sectionId, contentId, rows, selector, emptyMessage) {
        const values = rows.map(row => [selector(row)]).filter(([value]) => value);
        renderDetailSection(sectionId, contentId, values, emptyMessage);
    }

    function renderClauses(clauses) {
        const content = $('clausesContent');
        content.replaceChildren();

        if (!clauses.length) {
            const empty = document.createElement('div');
            empty.className = 'burglary-slip-clause-row burglary-slip-clause-empty';
            const label = document.createElement('span');
            label.className = 'burglary-slip-clause-text';
            label.textContent = 'No clauses are selected for this quotation.';
            empty.append(label);
            content.append(empty);
        } else {
            clauses.forEach(clause => {
                const row = document.createElement('div');
                row.className = 'burglary-slip-clause-row';
                const name = document.createElement('span');
                name.className = 'burglary-slip-clause-text';
                name.textContent = readProp(clause, 'name') || '—';
                const value = document.createElement('span');
                value.className = 'burglary-slip-clause-value';
                value.textContent = readProp(clause, 'value') || '-';
                row.append(name, value);
                content.append(row);
            });
        }
        $('clausesSection').hidden = false;
    }

    function renderDetailSection(sectionId, contentId, rows, emptyMessage) {
        const section = $(sectionId);
        const content = $(contentId);
        content.replaceChildren();
        const values = rows.length ? rows : [[emptyMessage]];
        values.forEach(([label, value], index) => {
            const row = document.createElement('div');
            row.className = 'cgl-slip-rfq-row burglary-slip-detail-row';
            if (value === undefined) {
                row.classList.add('burglary-slip-full-row');
                const text = document.createElement('span');
                text.textContent = label;
                row.append(text);
            } else {
                const number = document.createElement('span');
                number.className = 'cgl-slip-rfq-number';
                number.textContent = String(index + 1);
                const title = document.createElement('strong');
                title.textContent = label;
                const text = document.createElement('span');
                text.textContent = value == null || value === '' ? '—' : String(value);
                row.append(number, title, text);
            }
            content.append(row);
        });
        section.hidden = false;
    }

    function renderDetails(details) {
        const content = $('rfqContent');
        content.replaceChildren();
        details.forEach(([label, value], index) => {
            const row = document.createElement('div');
            row.className = 'cgl-slip-rfq-row';
            const number = document.createElement('span');
            number.className = 'cgl-slip-rfq-number';
            number.textContent = String(index + 1);
            const title = document.createElement('strong');
            title.textContent = label;
            const text = document.createElement('span');
            text.textContent = value == null || value === '' ? '—' : String(value);
            row.append(number, title, text);
            content.append(row);
        });
        $('rfqSection').hidden = false;
    }

    function renderLocations(locations) {
        const headers = [
            'Location No.', 'Company', 'Premises', 'Address',
            'P&M (Rs.)', 'Stock (Rs.)', 'Contents (Rs.)', 'Other (Rs.)',
            'Total Sum Insured (Rs.)'
        ];
        const componentKeys = ['pm', 'stock', 'contents', 'other'];
        const table = document.createElement('table');
        table.className = 'cgl-slip-table burglary-slip-location-table';
        const thead = document.createElement('thead');
        const headerRow = document.createElement('tr');
        headers.forEach(header => {
            const cell = document.createElement('th');
            cell.scope = 'col';
            cell.textContent = header;
            headerRow.append(cell);
        });
        thead.append(headerRow);
        table.append(thead);

        const tbody = document.createElement('tbody');
        const totals = new Map(componentKeys.map(key => [key, 0]));
        let totalSumInsured = 0;
        locations.forEach(location => {
            const row = document.createElement('tr');
            appendCell(row, readProp(location, 'locationNumber'));
            appendCell(row, readProp(location, 'companyName'), 'left');
            appendCell(row, readProp(location, 'premisesName'), 'left');
            appendCell(row, readProp(location, 'address'), 'left');
            const components = readProp(location, 'components') || [];
            componentKeys.forEach(key => {
                const component = components.find(item =>
                    String(readProp(item, 'key')).toLowerCase() === key);
                const enabled = Boolean(component && readProp(component, 'enabled'));
                const amount = enabled ? Number(readProp(component, 'amount') || 0) : 0;
                totals.set(key, totals.get(key) + amount);
                appendCell(row, enabled ? formatAmount(amount) : '—');
            });
            const sumInsured = Number(readProp(location, 'sumInsured') || 0);
            totalSumInsured += sumInsured;
            appendCell(row, formatAmount(sumInsured));
            tbody.append(row);
        });
        table.append(tbody);

        const tfoot = document.createElement('tfoot');
        const totalRow = document.createElement('tr');
        const totalLabel = document.createElement('td');
        totalLabel.colSpan = 4;
        totalLabel.textContent = 'TOTAL';
        totalRow.append(totalLabel);
        componentKeys.forEach(key => appendCell(totalRow, formatAmount(totals.get(key))));
        appendCell(totalRow, formatAmount(totalSumInsured));
        tfoot.append(totalRow);
        table.append(tfoot);
        $('annexureContent').replaceChildren(table);
        $('annexSection').hidden = locations.length === 0;
    }

    function appendCell(row, value, className = '') {
        const cell = document.createElement('td');
        cell.textContent = value == null || value === '' ? '—' : String(value);
        if (className) cell.className = className;
        row.append(cell);
    }

    function openMail() {
        $('mailMessageStatus').hidden = true;
        $('mailMessageStatus').textContent = '';
        $('excelAttachment').querySelector('input').checked = true;
        $('pdfAttachment').querySelector('input').checked = true;
        $('mailOverlay').hidden = false;
        $('mailDialog').hidden = false;
        $('mailTo').focus();
    }

    function closeMail() {
        recipientSearches.forEach(search => {
            window.clearTimeout(search.timer);
            search.controller?.abort();
        });
        recipientSearches.clear();
        ['mailTo', 'mailCc'].forEach(id => {
            $(`${id}Suggestions`).hidden = true;
            $(id).setAttribute('aria-expanded', 'false');
        });
        $('mailDialog').hidden = true;
        $('mailOverlay').hidden = true;
        $('openMail').focus();
    }

    function searchEmailRecipients(event) {
        const input = event.currentTarget;
        const suggestions = $(`${input.id}Suggestions`);
        const search = recipientSearches.get(input.id) || {};
        window.clearTimeout(search.timer);
        search.controller?.abort();
        search.controller = null;
        const term = input.value.split(/[;,]/).pop().trim();
        suggestions.replaceChildren();
        suggestions.hidden = true;
        input.setAttribute('aria-expanded', 'false');
        if (term.length < 2) {
            recipientSearches.set(input.id, search);
            return;
        }

        const cacheKey = term.toLocaleLowerCase();
        if (recipientCache.has(cacheKey)) {
            renderEmailSuggestions(input, recipientCache.get(cacheKey), term);
            recipientSearches.set(input.id, search);
            return;
        }

        search.timer = window.setTimeout(async () => {
            search.controller = new AbortController();
            try {
                const recipients = await requestJson(
                    `/api/cgl/email-recipients?searchTerm=${encodeURIComponent(term)}`,
                    { signal: search.controller.signal });
                if (input.value.split(/[;,]/).pop().trim().toLocaleLowerCase() !== cacheKey)
                    return;
                recipientCache.set(cacheKey, recipients);
                if (recipientCache.size > 50)
                    recipientCache.delete(recipientCache.keys().next().value);
                renderEmailSuggestions(input, recipients, term);
            } catch (error) {
                if (error.name !== 'AbortError')
                    renderSuggestionMessage(input, 'Unable to search email recipients.');
            }
        }, 400);
        recipientSearches.set(input.id, search);
    }

    function renderEmailSuggestions(input, recipients, term) {
        const suggestions = $(`${input.id}Suggestions`);
        suggestions.replaceChildren();
        const normalized = recipients.map(recipient => ({
            email: readProp(recipient, 'emailAddress') || '',
            group: readProp(recipient, 'groupName') || '',
            name: readProp(recipient, 'displayName') || ''
        })).filter(recipient => recipient.email);
        const groups = new Map();
        normalized.forEach(recipient => {
            const key = recipient.group.trim().toLocaleLowerCase();
            if (!key || !key.includes(term.toLocaleLowerCase())) return;
            if (!groups.has(key)) groups.set(key, { name: recipient.group, emails: new Map() });
            groups.get(key).emails.set(recipient.email.toLocaleLowerCase(), recipient.email);
        });
        groups.forEach(group => addEmailSuggestion(
            input, `Group: ${group.name}`, `${group.emails.size} recipient(s)`,
            () => addSelectedRecipients(input, [...group.emails.values()], group.name)));

        const unique = new Map();
        normalized.forEach(recipient => {
            if (!unique.has(recipient.email.toLocaleLowerCase()))
                unique.set(recipient.email.toLocaleLowerCase(), recipient);
        });
        unique.forEach(recipient => addEmailSuggestion(
            input,
            recipient.name ? `${recipient.name} <${recipient.email}>` : recipient.email,
            recipient.group,
            () => addSelectedRecipients(input, [recipient.email], null)));
        if (!suggestions.childElementCount)
            renderSuggestionMessage(input, 'No matching email recipients found.');
    }

    function addEmailSuggestion(input, title, detail, onSelect) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'cgl-mail-suggestion';
        button.setAttribute('role', 'option');
        const heading = document.createElement('strong');
        heading.textContent = title;
        button.append(heading);
        if (detail) {
            const description = document.createElement('small');
            description.textContent = detail;
            button.append(description);
        }
        button.addEventListener('click', onSelect);
        $(`${input.id}Suggestions`).append(button);
        showSuggestions(input);
    }

    function renderSuggestionMessage(input, message) {
        const suggestions = $(`${input.id}Suggestions`);
        const item = document.createElement('div');
        item.className = 'cgl-mail-suggestion';
        item.textContent = message;
        suggestions.replaceChildren(item);
        showSuggestions(input);
    }

    function showSuggestions(input) {
        $(`${input.id}Suggestions`).hidden = false;
        input.setAttribute('aria-expanded', 'true');
    }

    function addSelectedRecipients(input, addresses, groupName = null) {
        const value = input.value;
        const separator = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
        const preceding = separator < 0 ? [] : value.slice(0, separator)
            .split(/[;,]/).map(item => item.trim()).filter(Boolean);
        const selected = new Map();
        [...preceding, ...addresses].forEach(address => {
            if (address.trim()) selected.set(address.trim().toLocaleLowerCase(), address.trim());
        });
        input.value = selected.size ? `${[...selected.values()].join('; ')}; ` : '';
        if (input.id === 'mailTo') {
            const currentAddresses = new Set(selected.keys());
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
        $(`${input.id}Suggestions`).hidden = true;
        input.setAttribute('aria-expanded', 'false');
        input.focus();
    }

    async function resolveMsalInstance() {
        if (!window.msal?.PublicClientApplication)
            throw new Error('Microsoft sign-in library is unavailable. Reload the page and try again.');
        const config = window.OutlookGraphConfig;
        if (!config?.clientId || !config?.tenantId)
            throw new Error('Microsoft 365 configuration is unavailable.');
        if (msalInstance) return msalInstance;

        msalInstance = new window.msal.PublicClientApplication({
            auth: {
                clientId: config.clientId,
                authority: `https://login.microsoftonline.com/${encodeURIComponent(config.tenantId)}`,
                redirectUri: window.location.origin
            },
            cache: { cacheLocation: 'sessionStorage' }
        });
        await msalInstance.initialize();
        return msalInstance;
    }

    async function acquireGraphAccessToken() {
        const instance = await resolveMsalInstance();
        let account = instance.getActiveAccount() || instance.getAllAccounts()[0] || null;
        if (!account) {
            const result = await instance.loginPopup({ scopes: ['User.Read', 'Mail.Send'] });
            account = result.account;
            if (account) instance.setActiveAccount(account);
        }
        if (!account) throw new Error('Microsoft 365 sign-in was not completed.');

        try {
            const result = await instance.acquireTokenSilent({
                account,
                scopes: ['User.Read', 'Mail.Send']
            });
            return result.accessToken;
        } catch {
            const result = await instance.acquireTokenPopup({
                account,
                scopes: ['User.Read', 'Mail.Send']
            });
            return result.accessToken;
        }
    }

    async function connectMicrosoft365() {
        const button = $('connectMicrosoft365Button');
        button.disabled = true;
        button.textContent = 'Connecting...';
        try {
            await acquireGraphAccessToken();
            button.textContent = 'Microsoft 365 Connected';
            showMessage('Microsoft 365 connected. You can now send the Burglary slip by email.', true);
        } catch (error) {
            button.textContent = 'Connect Microsoft 365';
            showMessage(error.message || 'Unable to connect Microsoft 365.', false);
        } finally {
            button.disabled = false;
        }
    }

    async function sendMail() {
        const button = $('sendMailButton');
        const recipients = normalizeEmails($('mailTo').value);
        const ccRecipients = normalizeEmails($('mailCc').value);
        const subject = $('mailSubject').value.trim();
        const attachExcel = $('excelAttachment').querySelector('input').checked;
        const attachPdf = $('pdfAttachment').querySelector('input').checked;
        const emailPattern = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
        if (!recipients.length) return showMailError('Enter at least one recipient.');
        if (!subject) return showMailError('Subject is required.');
        if (![...recipients, ...ccRecipients].every(email => emailPattern.test(email)))
            return showMailError('Enter valid email addresses in To and CC.');
        const toSet = new Set(recipients.map(email => email.toLocaleLowerCase()));
        if (ccRecipients.some(email => toSet.has(email.toLocaleLowerCase())))
            return showMailError('An email address cannot be included in both To and CC.');
        if (!attachExcel && !attachPdf)
            return showMailError('Select at least one attachment.');

        const groupedRecipients = new Map();
        const individualRecipients = [];
        recipients.forEach(address => {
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

        button.disabled = true;
        button.textContent = 'Sending Mail...';
        $('mailMessageStatus').hidden = true;
        try {
            const accessToken = await acquireGraphAccessToken();
            $('connectMicrosoft365Button').textContent = 'Microsoft 365 Connected';
            const attachments = [];
            for (const format of [
                ...(attachExcel ? ['xlsx'] : []),
                ...(attachPdf ? ['pdf'] : [])
            ]) {
                const response = await requestFile(
                    `/api/burglary/slips/${encodeURIComponent(quoteId)}/${encodeURIComponent(quotationId)}` +
                    `/export?format=${format}`);
                const blob = await response.blob();
                if (!blob.size) throw new Error(`${format.toUpperCase()} attachment is empty.`);
                attachments.push({
                    name: getFileName(response, format),
                    contentType: format === 'xlsx'
                        ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                        : 'application/pdf',
                    contentBytes: await blobToBase64(blob)
                });
            }

            const attachmentBytes = attachments.reduce(
                (sum, attachment) => sum + Math.floor(attachment.contentBytes.length * 3 / 4), 0);
            if (attachmentBytes > 2.5 * 1024 * 1024)
                throw new Error('Selected attachments exceed Microsoft Graph’s 2.5 MB simple-send limit.');

            const graphAttachments = attachments.map(attachment => ({
                '@odata.type': '#microsoft.graph.fileAttachment',
                ...attachment
            }));
            async function sendGraphMessage(toAddresses, ccAddresses, messageSubject, messageBody) {
                const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify({
                        message: {
                            subject: messageSubject,
                            body: { contentType: 'Text', content: messageBody },
                            toRecipients: toAddresses.map(address => ({ emailAddress: { address } })),
                            ccRecipients: ccAddresses.map(address => ({ emailAddress: { address } })),
                            attachments: graphAttachments
                        },
                        saveToSentItems: true
                    })
                });
                if (!response.ok) {
                    const detail = (await response.text()).slice(0, 500);
                    throw new Error(`Microsoft Graph could not send the email (${response.status}): ${detail}`);
                }
            }

            for (const delivery of deliveries)
                await sendGraphMessage(delivery.addresses, ccRecipients, subject, $('mailMessage').value);

            if (ccRecipients.length) {
                const summaryBody =
                    `${$('mailMessage').value.trim()}\n\nTo Recipients Summary:\n${recipients.join('\n')}`;
                await sendGraphMessage(
                    ccRecipients, [], `${subject} — To Recipients Summary`, summaryBody);
            }

            closeMail();
            showMessage(
                `Burglary quotation email sent in ${deliveries.length} group/individual message(s)` +
                (ccRecipients.length ? ', with a separate To-recipient summary sent to CC.' : '.'),
                true);
        } catch (error) {
            showMailError(error.message || 'Unable to send the email.');
        } finally {
            button.disabled = false;
            button.textContent = 'Send Mail';
        }
    }

    function normalizeEmails(value) {
        return value.trim().replace(/[;,]\s*$/, '').split(/[;,]/)
            .map(email => email.trim()).filter(Boolean);
    }

    function blobToBase64(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => resolve(String(reader.result).split(',')[1] || '');
            reader.onerror = () => reject(new Error('Unable to prepare a mail attachment.'));
            reader.readAsDataURL(blob);
        });
    }

    function showMailError(message) {
        const status = $('mailMessageStatus');
        status.textContent = message;
        status.hidden = false;
    }

    async function exportDocument(format) {
        const buttons = {
            xlsx: $('exportExcel'),
            doc: $('exportWord'),
            pdf: $('exportPdf')
        };
        const button = buttons[format];
        button.disabled = true;
        try {
            const response = await requestFile(
                `/api/burglary/slips/${encodeURIComponent(quoteId)}/${encodeURIComponent(quotationId)}` +
                `/export?format=${encodeURIComponent(format)}`);
            const blob = await response.blob();
            if (!blob.size) throw new Error('The generated document was empty.');
            downloadBlob(blob, getFileName(response, format));
            showMessage(`${format.toUpperCase()} slip downloaded.`, true);
        } catch (error) {
            showMessage(error.message, false);
        } finally {
            button.disabled = false;
        }
    }

    async function requestJson(url, options = {}) {
        const response = await request(url, options);
        if (!response.ok) throw await responseError(response);
        return response.json();
    }

    async function requestFile(url) {
        const response = await request(url);
        if (!response.ok) throw await responseError(response);
        return response;
    }

    function request(url, options = {}) {
        const token = sessionStorage.getItem('authToken') || '';
        if (!token) {
            sessionStorage.clear();
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Please sign in again.');
        }
        return fetch(url, {
            ...options,
            headers: {
                'X-Login-Id': loginId,
                ...(selectedLocationId ? { 'X-Location-Id': selectedLocationId } : {}),
                Authorization: `Bearer ${token}`,
                ...(options.headers || {})
            }
        }).then(response => {
            if (response.status === 401) {
                sessionStorage.clear();
                window.location.replace('/AdminLogin.html');
                throw new Error('Your session has expired. Please sign in again.');
            }
            return response;
        });
    }

    async function responseError(response) {
        const body = await response.json().catch(() => null);
        return new Error(body?.message || body?.title || `Request failed (${response.status}).`);
    }

    function downloadBlob(blob, fileName) {
        const objectUrl = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = objectUrl;
        link.download = fileName;
        document.body.append(link);
        link.click();
        link.remove();
        window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
    }

    function getFileName(response, format) {
        const disposition = response.headers.get('Content-Disposition') || '';
        const utf8Match = disposition.match(/filename\*=UTF-8''([^;]+)/i);
        const quotedMatch = disposition.match(/filename="?([^";]+)"?/i);
        if (utf8Match) {
            try {
                return decodeURIComponent(utf8Match[1]);
            } catch {
                return utf8Match[1];
            }
        }
        return quotedMatch?.[1] || `Burglary_Quotation_${quoteId}.${format}`;
    }

    function formatDate(value) {
        const raw = String(value || '').slice(0, 10);
        const parts = raw.split('-');
        return parts.length === 3 ? `${parts[2]}-${parts[1]}-${parts[0]}` : '—';
    }

    function formatAmount(value) {
        return currency.format(Number(value) || 0);
    }

    function readProp(object, property) {
        return object?.[property] ?? object?.[property[0].toUpperCase() + property.slice(1)];
    }

    function showMessage(message, success) {
        const node = $('slipMessage');
        node.textContent = message;
        node.classList.toggle('success', success);
        node.classList.toggle('error', !success);
        node.hidden = !message;
    }

    function clearMessage() {
        showMessage('', true);
    }
}());
