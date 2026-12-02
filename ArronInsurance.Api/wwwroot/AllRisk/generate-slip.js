(function () {
    'use strict';

    const products = {
        40: { name: 'Public Liability Insurance - Industrial Policy', locationFields: ['paidUpCapital', 'turnover', 'limitOfLiability'] },
        41: { name: 'Public Liability Insurance - Non-industrial Policy', locationFields: ['paidUpCapital', 'turnover', 'limitOfLiability'] },
        42: { name: 'Public Liability Insurance - Act Policy', locationFields: ['paidUpCapital', 'turnover', 'limitOfLiability'] },
        50: { name: 'All Risk Insurance Policy', locationFields: ['annualTurnover'] }
    };
    const locationFields = {
        paidUpCapital: { label: 'Paid Up Capital', property: 'paidUpCapital' },
        turnover: { label: 'Turnover', property: 'turnover' },
        limitOfLiability: { label: 'Limit of Liability (AOA)', property: 'limitOfLiability' },
        annualTurnover: { label: 'Annual Turnover (Rs.)', property: 'annualTurnover' }
    };
    const $ = id => document.getElementById(id);
    const params = new URLSearchParams(window.location.search);
    const quoteId = Number(params.get('quoteId') || 0);
    const quotationId = Number(params.get('quotationId') || 0);
    const productId = Number(params.get('Info') || 0);
    const product = products[productId];
    const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
    const recipientCache = new Map();
    const recipientSearch = new Map();
    const selectedRecipientGroups = new Map();
    let quote = null;
    let msalInitialization = null;

    document.addEventListener('DOMContentLoaded', initialize);

    async function initialize() {
        if (!loginId || !sessionStorage.getItem('authToken')) {
            window.location.replace('/AdminLogin.html');
            return;
        }
        if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
            !Number.isSafeInteger(quotationId) || quotationId <= 0 || !product) {
            showMessage('A valid product, quote, and quotation reference is required.', false);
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
        $('backToQuote').href = calculationUrl();
        $('slipSubtitle').textContent = `Create an insurance slip for ${product.name}`;
        document.title = `${product.name} - Generate Slip`;
        $('mailSubject').value = `${product.name} - Quotation`;
        bindActions();

        try {
            showMessage('Loading quotation slip...', true);
            quote = await request(
                `/api/all-risk/view-all-risk-quotation/${quoteId}?quotationId=${quotationId}`);
            if (Number(value('productId')) !== productId)
                throw new Error('The quotation product does not match this generate-slip page.');

            renderSlip();
            await request(
                `/api/all-risk/slips/${quoteId}/mark-generated?quotationId=${quotationId}`,
                { method: 'POST' });
            params.set('Info', String(productId));
            window.history.replaceState(null, '', `${window.location.pathname}?${params}`);
            $('backToQuote').href = calculationUrl();
            $('slipActions').hidden = false;
            showMessage('', true);
        } catch (error) {
            showMessage(error.message, false);
        }
    }

    function bindActions() {
        $('exportExcel').addEventListener('click', () => void exportDocument('xlsx'));
        $('exportWord').addEventListener('click', () => void exportDocument('doc'));
        $('exportPdf').addEventListener('click', () => void exportDocument('pdf'));
        $('printSlip').addEventListener('click', printSlip);
        $('openEmail').addEventListener('click', openEmailDialog);
        $('connectMicrosoft365Button').addEventListener('click', () => void connectMicrosoft365());
        $('closeEmail').addEventListener('click', closeEmailDialog);
        $('cancelEmail').addEventListener('click', closeEmailDialog);
        $('emailForm').addEventListener('submit', sendEmail);
        ['mailTo', 'mailCc'].forEach(id => $(id).addEventListener('input', searchEmailRecipients));
        document.addEventListener('click', event => {
            if (!event.target.closest('.cgl-mail-recipient-wrap')) closeSuggestions();
        });
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && !$('mailOverlay').hidden) closeEmailDialog();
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

    function calculationUrl() {
        const url = new URL('/AllRisk/all-risk-calc.html', window.location.origin);
        url.searchParams.set('Info', String(productId));
        url.searchParams.set('quoteId', String(quoteId));
        url.searchParams.set('quotationId', String(quotationId));
        return `${url.pathname}${url.search}`;
    }

    function value(name) {
        const camel = name.charAt(0).toLowerCase() + name.slice(1);
        return quote?.[camel] ?? quote?.[name];
    }

    function renderSlip() {
        const policyType = value('TypeOfPolicy') || product.name;
        const associatedProductId = value('AssociatedProductId');
        const departmentId = value('DepartmentId');
        const associatedProduct = associatedProductId
            ? `${departmentId || ''}${departmentId ? ' / ' : ''}${associatedProductId}`
            : '';
        const policyPeriod = value('InceptionDate') && value('ExpiryDate')
            ? `${formatDate(value('InceptionDate'))} to ${formatDate(value('ExpiryDate'))}`
            : '';
        const rows = [
            ['Quote Number', value('QuoteNumber')],
            ['Name of Insured', value('InsuredName')],
            ['Type of Policy', policyType],
            ...(productId !== 50 && associatedProduct
                ? [['Associated Product (Department / Product ID)', associatedProduct]]
                : []),
            ['Insurance Company', value('InsuranceCompanyName')],
            ['Policy Period', policyPeriod],
            ['Occupancy', value('Occupancy')],
            ['Subject Matter Insured', value('SubjectMatterInsured')],
            ['Coverage', value('Coverage')],
            ['Sum Insured (Rs.)', formatAmount(value('SumInsured'))]
        ];
        const locations = value('Locations') || [];
        $('rfqSection').hidden = false;
        $('rfqContent').innerHTML = rows.map(([label, text], index) =>
            rfqRow(index + 1, label, text)).join('');
        $('annexSection').hidden = locations.length === 0;
        if (locations.length) renderLocations(locations);

        const notes = value('Notes') || '';
        $('notesSection').hidden = !notes.trim();
        $('notesContent').innerHTML = notes.trim()
            ? `<div class="cgl-slip-list-box">${escapeHtml(notes).replace(/\r?\n/g, '<br>')}</div>`
            : '';
    }

    function rfqRow(number, label, text) {
        const valueHtml = label === 'Name of Insured'
            ? String(text ?? '').split(',').map(part => escapeHtml(part.trim())).join('<br>')
            : escapeHtml(text).replace(/\r?\n/g, '<br>');
        return `<div class="cgl-slip-rfq-row"><span class="cgl-slip-rfq-number">${number}</span>
            <strong>${escapeHtml(label)}</strong><span>${valueHtml}</span></div>`;
    }

    function renderLocations(locations) {
        const fields = product.locationFields;
        const premiumFields = [
            { label: 'Net Premium', property: 'netPremium' },
            ...(productId === 50
                ? [
                    { label: 'STFI Premium', property: 'stfiPremium' },
                    { label: 'EQ Premium', property: 'eqPremium' }
                ]
                : [])
        ];
        const headers = [
            'Location No.', 'Company Name', 'Company Code', 'Type of Plant',
            ...fields.map(fieldId => locationFields[fieldId].label),
            ...premiumFields.map(field => field.label)
        ];
        const totalFields = [
            ...fields.map(fieldId => ({ property: fieldId })),
            ...premiumFields.map(field => ({ property: field.property }))
        ];
        const totals = Object.fromEntries(totalFields.map(field => [
            field.property,
            { amount: 0, hasValue: false }
        ]));
        const ordered = [...locations].sort((left, right) =>
            Number(left.locationNo ?? left.LocationNo) - Number(right.locationNo ?? right.LocationNo));
        const rows = ordered.map(location => {
            const companyName = location.entityName ?? location.EntityName ?? '';
            const companyCode = location.coCode ?? location.CoCode ?? '';
            const amounts = fields.map(fieldId => {
                const field = locationFields[fieldId];
                const rawAmount = location[field.property] ??
                    location[field.property[0].toUpperCase() + field.property.slice(1)];
                const amount = Number(rawAmount);
                if (rawAmount != null && Number.isFinite(amount)) {
                    totals[fieldId].amount += amount;
                    totals[fieldId].hasValue = true;
                }
                return rawAmount == null ? '-' : formatAmount(amount);
            });
            const premiumAmounts = premiumFields.map(field => {
                const rawAmount = location[field.property] ??
                    location[field.property[0].toUpperCase() + field.property.slice(1)];
                const amount = Number(rawAmount);
                if (rawAmount != null && Number.isFinite(amount)) {
                    totals[field.property].amount += amount;
                    totals[field.property].hasValue = true;
                }
                return rawAmount == null ? '-' : formatAmount(amount);
            });
            return `<tr>
                <td>${escapeHtml(location.locationNo ?? location.LocationNo)}</td>
                <td class="left">${escapeHtml(companyName)}</td>
                <td>${escapeHtml(companyCode)}</td>
                <td>${escapeHtml(location.typeOfPlant ?? location.TypeOfPlant ?? '')}</td>
                ${amounts.map(amount => `<td>${amount}</td>`).join('')}
                ${premiumAmounts.map(amount => `<td>${amount}</td>`).join('')}
            </tr>`;
        });
        const totalCells = totalFields.map(field => {
            const total = totals[field.property];
            return `<td>${total.hasValue ? formatAmount(total.amount) : '-'}</td>`;
        }).join('');
        const columnWidths = (productId === 50
            ? [5, 14, 7, 9, 10, 8, 8, 8]
            : [5, 14, 7, 9, 8, 8, 10, 8])
            .map(width => width / 69 * 100);
        $('annexureContent').innerHTML = `<table class="cgl-slip-table all-risk-slip-location-table">
            <colgroup>${columnWidths.map(width => `<col style="width:${width}%">`).join('')}</colgroup>
            <thead><tr>${headers.map(header => `<th>${escapeHtml(header)}</th>`).join('')}</tr></thead>
            <tbody>${rows.join('')}</tbody>
            <tfoot><tr><td colspan="4">TOTAL</td>${totalCells}</tr></tfoot>
        </table>`;
    }

    async function request(url, options = {}) {
        const token = sessionStorage.getItem('authToken') || '';
        if (!token) {
            sessionStorage.clear();
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Please sign in again.');
        }
        const response = await fetch(url, {
            ...options,
            headers: {
                'X-Login-Id': loginId,
                Authorization: `Bearer ${token}`,
                ...(options.headers || {})
            }
        });
        if (response.status === 401) {
            sessionStorage.clear();
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Please sign in again.');
        }
        if (!response.ok) {
            const body = await response.json().catch(() => null);
            throw new Error(body?.message || body?.title || `Request failed (${response.status}).`);
        }
        return response.json();
    }

    async function exportDocument(format) {
        const button = $({ xlsx: 'exportExcel', doc: 'exportWord', pdf: 'exportPdf' }[format]);
        button.disabled = true;
        try {
            const file = await fetchExport(format);
            downloadBlob(file.blob, file.name);
            const name = { xlsx: 'Excel workbook', doc: 'Word document', pdf: 'PDF document' }[format];
            showMessage(`${name} downloaded.`, true);
        } catch (error) {
            showMessage(error.message, false);
        } finally {
            button.disabled = false;
        }
    }

    async function fetchExport(format) {
        const token = sessionStorage.getItem('authToken') || '';
        if (!token) throw new Error('Your session has expired. Please sign in again.');
        const response = await fetch(
            `/api/all-risk/slips/${quoteId}/export?quotationId=${quotationId}&format=${encodeURIComponent(format)}`,
            { headers: { 'X-Login-Id': loginId, Authorization: `Bearer ${token}` } });
        if (response.status === 401) {
            sessionStorage.clear();
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Please sign in again.');
        }
        if (!response.ok) {
            const body = await response.json().catch(() => null);
            throw new Error(body?.message || body?.title || `Export failed (${response.status}).`);
        }
        const blob = await response.blob();
        if (!blob.size) throw new Error(`The ${format.toUpperCase()} document is empty.`);
        return { blob, name: exportFileName(format) };
    }

    function exportFileName(format) {
        const shortPolicyNames = {
            40: 'PL_Industrial',
            41: 'PL_NonIndustrial',
            42: 'PL_Act',
            50: 'AllRisk'
        };
        const safePolicyType = shortPolicyNames[productId] || 'Policy';
        const quoteNumber = value('QuoteNumber') || quoteId;
        const safeQuoteNumber = String(quoteNumber).replace(/[^a-zA-Z0-9]/g, '') || quoteId;
        return `${safePolicyType}_Quotation_${safeQuoteNumber}.${format}`;
    }

    function downloadBlob(blob, filename) {
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = filename;
        document.body.appendChild(link);
        link.click();
        link.remove();
        window.setTimeout(() => URL.revokeObjectURL(url), 1000);
    }

    function printSlip() {
        const sections = [...document.querySelectorAll('.cgl-slip-section')];
        const previous = sections.map(section => ({
            section,
            expanded: section.querySelector('.cgl-slip-section-head').getAttribute('aria-expanded') === 'true'
        }));
        previous.forEach(({ section }) => setSectionExpanded(section, true));
        window.addEventListener('afterprint', () => {
            previous.forEach(({ section, expanded }) => setSectionExpanded(section, expanded));
        }, { once: true });
        window.print();
    }

    function setSectionExpanded(section, expanded) {
        section.classList.toggle('collapsed', !expanded);
        const head = section.querySelector('.cgl-slip-section-head');
        head.setAttribute('aria-expanded', String(expanded));
        section.querySelector('.cgl-slip-section-content').hidden = !expanded;
        section.querySelector('.section-arrow').textContent = expanded ? '⌃' : '⌄';
    }

    function openEmailDialog() {
        $('mailError').hidden = true;
        $('mailError').textContent = '';
        $('mailAttachmentName').textContent =
            `${exportFileName('xlsx').replace(/\.xlsx$/, '')} - Excel + PDF`;
        $('mailOverlay').hidden = false;
        $('mailTo').focus();
    }

    function closeEmailDialog() {
        recipientSearch.forEach(state => {
            window.clearTimeout(state.timer);
            state.controller?.abort();
        });
        recipientSearch.clear();
        closeSuggestions();
        $('mailOverlay').hidden = true;
    }

    function closeSuggestions() {
        ['mailTo', 'mailCc'].forEach(id => {
            $(`${id}Suggestions`).hidden = true;
            $(id).setAttribute('aria-expanded', 'false');
        });
    }

    function searchEmailRecipients(event) {
        const input = event.currentTarget;
        const state = recipientSearch.get(input.id) || {};
        window.clearTimeout(state.timer);
        state.controller?.abort();
        const term = input.value.split(/[;,]/).pop().trim();
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();
        list.hidden = true;
        input.setAttribute('aria-expanded', 'false');
        if (term.length < 2) return;

        const key = term.toLocaleLowerCase();
        if (recipientCache.has(key)) {
            renderRecipientSuggestions(input, recipientCache.get(key), term);
            return;
        }
        state.timer = window.setTimeout(async () => {
            state.controller = new AbortController();
            try {
                const recipients = await request(
                    `/api/cgl/email-recipients?searchTerm=${encodeURIComponent(term)}`,
                    { signal: state.controller.signal });
                if (input.value.split(/[;,]/).pop().trim().toLocaleLowerCase() !== key) return;
                recipientCache.set(key, recipients);
                if (recipientCache.size > 50) recipientCache.delete(recipientCache.keys().next().value);
                renderRecipientSuggestions(input, recipients, term);
            } catch (error) {
                if (error.name !== 'AbortError') renderSuggestionMessage(input, 'Unable to search email recipients.');
            }
        }, 450);
        recipientSearch.set(input.id, state);
    }

    function renderRecipientSuggestions(input, recipients, term) {
        const list = $(`${input.id}Suggestions`);
        const normalized = recipients.map(recipient => ({
            email: recipient.emailAddress ?? recipient.EmailAddress ?? '',
            group: recipient.groupName ?? recipient.GroupName ?? '',
            name: recipient.displayName ?? recipient.DisplayName ?? ''
        })).filter(recipient => recipient.email);
        const groups = new Map();
        normalized.forEach(recipient => {
            const key = recipient.group.trim().toLocaleLowerCase();
            if (!key || !key.includes(term.toLocaleLowerCase())) return;
            if (!groups.has(key)) groups.set(key, { name: recipient.group.trim(), addresses: new Map() });
            groups.get(key).addresses.set(recipient.email.toLocaleLowerCase(), recipient.email);
        });
        groups.forEach(group => addSuggestion(
            input, `Group: ${group.name}`, `${group.addresses.size} email recipient(s)`,
            () => addRecipients(input, [...group.addresses.values()], group.name)));

        const unique = new Map();
        normalized.forEach(recipient => {
            const key = recipient.email.toLocaleLowerCase();
            if (!unique.has(key)) unique.set(key, recipient);
        });
        unique.forEach(recipient => addSuggestion(
            input,
            recipient.name ? `${recipient.name} <${recipient.email}>` : recipient.email,
            recipient.group,
            () => addRecipients(input, [recipient.email], null)));
        if (!list.childElementCount) renderSuggestionMessage(input, 'No matching email recipients found.');
        else showSuggestions(input, list);
    }

    function addSuggestion(input, label, detail, onSelect) {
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
        $(`${input.id}Suggestions`).appendChild(button);
        showSuggestions(input, $(`${input.id}Suggestions`));
    }

    function renderSuggestionMessage(input, text) {
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();
        const message = document.createElement('div');
        message.className = 'cgl-mail-suggestion';
        message.textContent = text;
        list.appendChild(message);
        showSuggestions(input, list);
    }

    function showSuggestions(input, list) {
        list.hidden = false;
        input.setAttribute('aria-expanded', 'true');
    }

    function addRecipients(input, addresses, groupName = null) {
        const values = input.value;
        const splitAt = Math.max(values.lastIndexOf(';'), values.lastIndexOf(','));
        const previous = splitAt < 0 ? [] :
            values.slice(0, splitAt).split(/[;,]/).map(item => item.trim()).filter(Boolean);
        const unique = new Map();
        [...previous, ...addresses].forEach(address => {
            const trimmed = address.trim();
            if (trimmed) unique.set(trimmed.toLocaleLowerCase(), trimmed);
        });
        input.value = unique.size ? `${[...unique.values()].join('; ')}; ` : '';
        if (input.id === 'mailTo') {
            const currentAddresses = new Set(unique.keys());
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
        closeSuggestions();
        input.focus();
    }

    async function sendEmail(event) {
        event.preventDefault();
        const to = splitEmails($('mailTo').value);
        const cc = splitEmails($('mailCc').value);
        const subject = $('mailSubject').value.trim();
        if (!to.length) return showEmailError('Enter at least one recipient or select a group.');
        if (!subject) return showEmailError('Subject is required.');
        const valid = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
        if (![...to, ...cc].every(email => valid.test(email)))
            return showEmailError('Please enter valid email addresses in To and CC.');
        const toAddresses = new Set(to.map(email => email.toLocaleLowerCase()));
        const duplicateCc = cc.filter(email => toAddresses.has(email.toLocaleLowerCase()));
        if (duplicateCc.length)
            return showEmailError(`${[...new Set(duplicateCc)].join(', ')} already present in To. Please remove them from CC.`);

        for (const address of selectedRecipientGroups.keys()) {
            if (!toAddresses.has(address))
                selectedRecipientGroups.delete(address);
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

        const button = $('sendEmail');
        button.disabled = true;
        button.textContent = 'Sending Mail...';
        showEmailError('');
        try {
            const accessToken = await getMicrosoftAccessToken();
            if (!sessionStorage.getItem('authToken'))
                throw new Error('Your application session has expired. Please log in again.');
            const files = await Promise.all([fetchExport('xlsx'), fetchExport('pdf')]);
            if (files.reduce((total, file) => total + file.blob.size, 0) > 2.5 * 1024 * 1024)
                throw new Error('The combined Excel and PDF attachments exceed 2.5 MB. A Microsoft Graph upload-session flow is required for larger attachments.');

            const attachments = await Promise.all(files.map(async file => ({
                '@odata.type': '#microsoft.graph.fileAttachment',
                name: file.name,
                contentType: file.blob.type || (file.name.endsWith('.xlsx')
                    ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                    : 'application/pdf'),
                contentBytes: await blobToBase64(file.blob)
            })));
            async function sendGraphMessage(toAddresses, ccAddresses, messageSubject, messageBody) {
                const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                method: 'POST',
                headers: { Authorization: `Bearer ${accessToken}`, 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    message: {
                        subject: messageSubject,
                        body: { contentType: 'Text', content: messageBody },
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
                await sendGraphMessage(delivery.addresses, cc, subject, $('mailMessage').value);
            if (cc.length) {
                const summaryBody =
                    `${$('mailMessage').value.trim()}\n\nTo Recipients Summary:\n${to.join('\n')}`;
                await sendGraphMessage(cc, [], `${subject} — To Recipients Summary`, summaryBody);
            }

            closeEmailDialog();
            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'success',
                    title: 'Mail Sent Successfully',
                    text: `The quotation email was sent in ${deliveries.length} group/individual message(s)` +
                        (cc.length ? ', with a separate To-recipient summary sent to CC.' : '.') +
                        ' Excel and PDF were attached.',
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                showMessage(
                    `Quotation email sent in ${deliveries.length} group/individual message(s)` +
                    (cc.length ? ', with a separate To-recipient summary sent to CC.' : '.'),
                    true);
            }
        } catch (error) {
            console.error('AllRisk Microsoft 365 email error:', error);
            showEmailError(error.message || 'Unable to send the email.');
        } finally {
            button.disabled = false;
            button.textContent = 'Send Mail';
        }
    }

    async function connectMicrosoft365() {
        const button = $('connectMicrosoft365Button');
        button.disabled = true;
        const originalText = button.textContent;
        button.textContent = 'Connecting...';
        try {
            await getMicrosoftAccessToken();
            button.textContent = 'Microsoft 365 Connected';
            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'success',
                    title: 'Microsoft 365 Connected',
                    text: 'You can now send quotation emails directly from your Microsoft 365 mailbox.',
                    confirmButtonColor: '#2a6ab1'
                });
            }
        } catch (error) {
            button.textContent = originalText;
            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'error',
                    title: 'Microsoft 365 Connection Failed',
                    text: error.message || 'Unable to connect Microsoft 365.',
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                alert(error.message || 'Unable to connect Microsoft 365.');
            }
        } finally {
            button.disabled = false;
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
        let result;
        try {
            result = await msal.acquireTokenSilent({ account, scopes: ['User.Read', 'Mail.Send'] });
        } catch {
            result = await msal.acquireTokenPopup({ account, scopes: ['User.Read', 'Mail.Send'] });
        }
        if (!result?.accessToken) throw new Error('Unable to obtain Microsoft Graph access token.');
        return result.accessToken;
    }

    async function resolveMsalInstance() {
        if (window.msalInstance?.getAllAccounts) return window.msalInstance;
        if (!msalInitialization) {
            msalInitialization = (async () => {
                if (!window.msal && !window.msalInstance)
                    await loadScript('https://cdn.jsdelivr.net/npm/@azure/msal-browser@4.25.0/lib/msal-browser.min.js');
                if (!window.msalReady && !window.msalInstance)
                    await loadScript('/js/msal-config.js');
                const instance = window.msalReady
                    ? await Promise.race([
                        window.msalReady,
                        new Promise((_, reject) => window.setTimeout(
                            () => reject(new Error('Microsoft authentication initialization timed out.')), 10000))
                    ])
                    : window.msalInstance;
                if (!instance?.getAllAccounts)
                    throw new Error('Microsoft authentication could not initialize. Check the MSAL configuration.');
                window.msalInstance = instance;
                return instance;
            })().catch(error => {
                msalInitialization = null;
                throw error;
            });
        }
        return msalInitialization;
    }

    function loadScript(src) {
        return new Promise((resolve, reject) => {
            const existing = [...document.scripts].find(script => script.src === new URL(src, window.location.href).href);
            if (existing) {
                if (existing.dataset.loaded === 'true') return resolve();
                existing.addEventListener('load', resolve, { once: true });
                existing.addEventListener('error', () => reject(new Error(`Could not load ${src}.`)), { once: true });
                return;
            }
            const script = document.createElement('script');
            script.src = src;
            script.async = true;
            script.addEventListener('load', () => {
                script.dataset.loaded = 'true';
                resolve();
            }, { once: true });
            script.addEventListener('error', () => reject(new Error(`Could not load ${src}.`)), { once: true });
            document.head.appendChild(script);
        });
    }

    function splitEmails(value) {
        return value.trim().replace(/[;,]\s*$/, '').split(/[;,]/).map(email => email.trim()).filter(Boolean);
    }

    function showEmailError(message) {
        $('mailError').textContent = message || '';
        $('mailError').hidden = !message;
    }

    function blobToBase64(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => resolve(reader.result.substring(reader.result.indexOf(',') + 1));
            reader.onerror = () => reject(new Error('Unable to read email attachment.'));
            reader.readAsDataURL(blob);
        });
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
            : '0.00';
    }

    function escapeHtml(value) {
        return String(value ?? '').replace(/[&<>"']/g, character => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
        })[character]);
    }

    function showMessage(text, success) {
        const message = $('slipMessage');
        if (!text) {
            message.hidden = true;
            message.textContent = '';
            return;
        }
        message.textContent = text;
        message.className = `cgl-message ${success ? 'success' : 'error'}`;
        message.hidden = false;
        if (!success) message.setAttribute('role', 'alert');
        else message.setAttribute('role', 'status');
    }
})();
