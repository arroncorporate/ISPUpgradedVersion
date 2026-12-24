(function () {
    'use strict';

    let quotation = null;
    let msalInitialization = null;
    let exporting = false;
    const recipientSearch = new Map();
    const recipientCache = new Map();
    const selectedRecipientGroups = new Map();

    document.addEventListener('DOMContentLoaded', function () {
        const loginName = sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID');
        if (loginName) document.getElementById('welcomeUser').textContent = 'Welcome ' + loginName;
        document.getElementById('logoutBtn').addEventListener('click', logout);
        document.getElementById('printSlip').addEventListener('click', function () {
            window.print();
        });
        document.querySelectorAll('[data-export-format]').forEach(function (button) {
            button.addEventListener('click', function () {
                void exportSlip(button);
            });
        });
        document.getElementById('openMail').addEventListener('click', openMail);
        document.getElementById('closeMail').addEventListener('click', closeMail);
        document.getElementById('cancelMail').addEventListener('click', closeMail);
        document.getElementById('connectMicrosoft365Button').addEventListener('click', function () {
            void connectMicrosoft365();
        });
        document.getElementById('emailForm').addEventListener('submit', function (event) {
            void sendEmail(event);
        });
        $('mailAttachmentList').addEventListener('click', removeAttachment);
        ['mailTo', 'mailCc'].forEach(function (id) {
            $(id).addEventListener('input', function (event) {
                if (id === 'mailTo') updateSelectedRecipientGroups();
                searchRecipients(event);
            });
        });
        document.addEventListener('click', function (event) {
            if (!event.target.closest('.fidelity-recipient-wrap')) closeRecipientSuggestions();
        });
        document.getElementById('mailOverlay').addEventListener('click', function (event) {
            if (event.target === $('mailOverlay')) closeMail();
        });
        document.addEventListener('keydown', function (event) {
            if (event.key === 'Escape' && !$('mailOverlay').hidden) closeMail();
        });
        document.querySelectorAll('.fidelity-slip-section-head').forEach(function (button) {
            button.addEventListener('click', function () {
                const section = button.closest('.fidelity-slip-section');
                const expanded = button.getAttribute('aria-expanded') === 'true';
                button.setAttribute('aria-expanded', String(!expanded));
                section.classList.toggle('collapsed', expanded);
            });
        });
        void loadSlip();
    });

    function $(id) {
        return document.getElementById(id);
    }

    function authHeaders() {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const headers = {};
        if (token) {
            headers.Authorization = /^\s*Bearer\s/i.test(token) ? token.trim() : 'Bearer ' + token.trim();
        }
        const locationId = new URLSearchParams(window.location.search).get('locationId') ||
            sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation');
        if (locationId) headers['X-Location-Id'] = locationId;
        return headers;
    }

    async function api(url, options) {
        const requestOptions = Object.assign({}, options || {});
        requestOptions.headers = Object.assign({}, authHeaders(), requestOptions.headers || {});
        const response = await fetch(url, requestOptions);
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        if (!response.ok) {
            const route = new URL(url, window.location.href).pathname;
            let message = 'Request failed (' + response.status + ') for ' + route + '.';
            if (response.status === 404) {
                message += ' Confirm the API is deployed and its process has been restarted.';
            }
            try {
                const problem = await response.json();
                message = problem.message || problem.title || message;
            } catch (error) {
                console.warn('Unable to parse the Fidelity API error response.', error);
            }
            throw new Error(message);
        }
        return response.json();
    }

    async function loadSlip() {
        setLoading(true, 'Loading generated slip...');
        try {
            const params = new URLSearchParams(window.location.search);
            const quoteId = Number(params.get('quoteId') || 0);
            const quotationId = Number(params.get('quotationId') || 0);
            if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
                !Number.isSafeInteger(quotationId) || quotationId <= 0) {
                showMessage('A valid quoteId and quotationId are required to view a Fidelity slip.');
                return;
            }
            const calculationUrl = new URL('fidelity-calc.html', window.location.href);
            calculationUrl.searchParams.set('quoteId', String(quoteId));
            calculationUrl.searchParams.set('quotationId', String(quotationId));
            const locationId = params.get('locationId');
            if (locationId) calculationUrl.searchParams.set('locationId', locationId);
            $('backToQuote').href = calculationUrl.href;

            const quote = await api(
                '/api/fidelity/quotations/get/' + quoteId + '/' + quotationId);
            if (quote.status !== 'Generated') {
                showMessage('This quotation has not been generated. Generate it from the calculation page first.');
                return;
            }
            let insuranceCompanyName = '—';
            const companies = await api('/api/common/insurance-companies');
            const company = (Array.isArray(companies) ? companies : []).find(function (entry) {
                return Number(entry.id === undefined ? entry.Id : entry.id) ===
                    Number(quote.insuranceCompanyId);
            });
            if (company) {
                insuranceCompanyName = company.companyName === undefined
                    ? company.CompanyName
                    : company.companyName;
            }
            renderSlip(quote, insuranceCompanyName);
            quotation = quote;
            document.title = 'Fidelity RFQ - ' + quote.quoteNumber;
            $('slipSubtitle').textContent =
                'Review quotation ' + quote.quoteNumber + ' and prepare the insurance slip.';
            document.querySelectorAll('.fidelity-slip-section').forEach(function (section) {
                section.hidden = false;
            });
            $('notesSection').hidden = !String(quote.notes || '').trim();
            updateSectionNumbers();
            $('slipActions').hidden = false;
            $('printSlip').disabled = false;
            $('pageMessage').hidden = true;
        } catch (error) {
            showMessage(error.message);
        } finally {
            setLoading(false);
        }
    }

    function renderSlip(quote, insuranceCompanyName) {
        renderRows('clientContent', [
            ['Quote Number', quote.quoteNumber],
            ['Name of the Insured', quote.insuredName],
            ['Insured Address', quote.insuredAddress],
            ['Location to Be Covered', quote.coveredLocation],
            ['Total Sum Insured', formatCurrency(quote.totalSumInsured)],
            ['Net Payable Premium', formatCurrency(quote.netPayablePremium)]
        ]);
        renderRows('policyContent', [
            ['Insurance Company', insuranceCompanyName],
            ['Previous Policy Number', quote.previousPolicyNumber],
            ['Policy Period', formatDate(quote.inceptionDate) + ' to ' + formatDate(quote.expiryDate)],
            ['Type of Policy', quote.policyType],
            ['Category of Employees to Be Covered', quote.employeeCategory]
        ]);
        renderRows('coverageContent', [
            ['Number of Employees', quote.employeeCount],
            ['Per Person Sum Insured', formatCurrency(quote.perPersonSumInsured)],
            ['Excess', quote.excess]
        ]);
        $('notesContent').textContent = String(quote.notes || '').trim();
    }

    function renderRows(containerId, rows) {
        const container = $(containerId);
        container.replaceChildren();
        rows.forEach(function (row, index) {
            appendRow(container, row[0], row[1], index + 1, row[2]);
        });
    }

    function appendRow(container, label, value, index, className) {
        const row = document.createElement('div');
        row.className = 'fidelity-slip-row';
        if (className) row.classList.add(className);
        const number = document.createElement('span');
        number.className = 'fidelity-slip-row-number';
        number.textContent = String(index);
        const heading = document.createElement('strong');
        heading.textContent = label;
        const description = document.createElement('span');
        description.className = 'fidelity-slip-row-value';
        description.textContent =
            value === null || value === undefined || value === '' ? '—' : String(value);
        row.append(number, heading, description);
        container.appendChild(row);
    }

    function updateSectionNumbers() {
        document.querySelectorAll('.fidelity-slip-section:not([hidden]) .fidelity-slip-section-head b')
            .forEach(function (number, index) {
                number.textContent = String(index + 1);
            });
    }

    async function exportSlip(button) {
        if (exporting || !quotation) return;
        const format = button.dataset.exportFormat;
        exporting = true;
        document.querySelectorAll('[data-export-format]').forEach(function (item) {
            item.disabled = true;
        });
        setLoading(true, 'Generating ' + format.toUpperCase() + ' quote slip...');
        try {
            const file = await fetchExport(format);
            downloadBlob(file.blob, file.name);
        } catch (error) {
            showMessage(error.message);
        } finally {
            exporting = false;
            document.querySelectorAll('[data-export-format]').forEach(function (item) {
                item.disabled = false;
            });
            setLoading(false);
        }
    }

    async function fetchExport(format) {
        const response = await authorizedFetch(
            '/api/fidelity/quotations/' + encodeURIComponent(quotation.quoteId) +
            '/' + encodeURIComponent(quotation.quotationId) +
            '/export?format=' + encodeURIComponent(format));
        if (!response.ok)
            throw await responseError(response, 'Unable to prepare ' + format.toUpperCase() + ' quote slip');
        const blob = await response.blob();
        if (!blob.size) throw new Error('The ' + format.toUpperCase() + ' quote slip file is empty.');
        return {
            blob: blob,
            name: fileNameFromResponse(response) ||
                'Fidelity_' + quotation.quoteNumber + '.' + format
        };
    }

    async function authorizedFetch(url, options) {
        const response = await fetch(url, Object.assign(
            { headers: authHeaders() },
            options || {}));
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        return response;
    }

    async function responseError(response, action) {
        let message = action + ' (' + response.status + ').';
        try {
            const problem = await response.json();
            message = problem.message || problem.title || message;
        } catch (error) {
            console.warn('Unable to parse the Fidelity export error response.', error);
        }
        return new Error(message);
    }

    function fileNameFromResponse(response) {
        const disposition = response.headers.get('Content-Disposition') || '';
        const encoded = disposition.match(/filename\*=UTF-8''([^;]+)/i);
        if (encoded) {
            try {
                return decodeURIComponent(encoded[1]);
            } catch (error) {
                console.warn('Unable to decode the Fidelity export filename.', error);
            }
        }
        const plain = disposition.match(/filename="?([^";]+)"?/i);
        return plain ? plain[1] : '';
    }

    function downloadBlob(blob, fileName) {
        const objectUrl = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = objectUrl;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        link.remove();
        window.setTimeout(function () {
            URL.revokeObjectURL(objectUrl);
        }, 1000);
    }

    function openMail() {
        if (!quotation) return;
        $('mailError').hidden = true;
        $('mailError').textContent = '';
        $('mailSubject').value = 'Request for Quotation - Fidelity Guarantee ' + quotation.quoteNumber;
        if (!$('attachExcel').checked && !$('attachPdf').checked) {
            $('attachExcel').checked = true;
            $('attachPdf').checked = true;
        }
        renderMailAttachments();
        $('mailOverlay').hidden = false;
        $('mailTo').focus();
    }

    function closeMail() {
        recipientSearch.forEach(function (state) {
            window.clearTimeout(state.timer);
            if (state.controller) state.controller.abort();
        });
        recipientSearch.clear();
        closeRecipientSuggestions();
        $('mailOverlay').hidden = true;
    }

    function renderMailAttachments() {
        const container = $('mailAttachmentList');
        container.replaceChildren();
        [
            { checkboxId: 'attachExcel', format: 'xlsx', label: 'Excel RFQ' },
            { checkboxId: 'attachPdf', format: 'pdf', label: 'PDF RFQ' }
        ].filter(function (item) {
            return $(item.checkboxId).checked;
        }).forEach(function (item) {
            const row = document.createElement('div');
            row.className = 'fidelity-mail-attachment-row';
            const icon = document.createElement('span');
            icon.className = 'fidelity-mail-attachment-icon';
            icon.setAttribute('aria-hidden', 'true');
            icon.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M21.4 11.1 12.2 20.3a6 6 0 0 1-8.5-8.5l9.2-9.2a4 4 0 0 1 5.7 5.7l-9.2 9.2a2 2 0 0 1-2.8-2.8l8.5-8.5"/></svg>';
            const name = document.createElement('span');
            name.className = 'fidelity-mail-attachment-name';
            name.textContent = 'Fidelity_' + quotation.quoteNumber + '.' + item.format;
            const remove = document.createElement('button');
            remove.className = 'fidelity-mail-attachment-remove';
            remove.type = 'button';
            remove.dataset.attachmentCheckbox = item.checkboxId;
            remove.setAttribute('aria-label', 'Remove ' + item.label + ' attachment');
            remove.textContent = '\u00D7';
            row.append(icon, name, remove);
            container.appendChild(row);
        });
        if (!container.childElementCount) {
            const empty = document.createElement('div');
            empty.className = 'fidelity-mail-attachment-empty';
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

    function searchRecipients(event) {
        const input = event.currentTarget;
        const list = $(input.id + 'Suggestions');
        const state = recipientSearch.get(input.id) || {};
        window.clearTimeout(state.timer);
        if (state.controller) state.controller.abort();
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

        state.timer = window.setTimeout(async function () {
            state.controller = new AbortController();
            try {
                const recipients = await api(
                    '/api/fidelity/email-recipients?searchTerm=' + encodeURIComponent(term),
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
        const list = $(input.id + 'Suggestions');
        list.replaceChildren();
        const normalized = recipients.map(function (item) {
            return {
                email: item.emailAddress || item.EmailAddress || '',
                group: item.groupName || item.GroupName || '',
                display: item.displayName || item.DisplayName || ''
            };
        }).filter(function (item) { return item.email; });
        const groups = new Map();
        normalized.forEach(function (item) {
            const key = item.group.trim().toLocaleLowerCase();
            if (!key || !key.includes(term.toLocaleLowerCase())) return;
            if (!groups.has(key)) groups.set(key, { name: item.group, emails: new Map() });
            groups.get(key).emails.set(item.email.toLocaleLowerCase(), item.email);
        });
        groups.forEach(function (group) {
            addRecipientSuggestion(
                input,
                'Group: ' + group.name,
                group.emails.size + ' recipient(s)',
                function () { addRecipients(input, Array.from(group.emails.values()), group.name); });
        });

        const unique = new Map();
        normalized.forEach(function (item) {
            const key = item.email.toLocaleLowerCase();
            if (!unique.has(key)) unique.set(key, item);
        });
        unique.forEach(function (item) {
            addRecipientSuggestion(
                input,
                item.display ? item.display + ' <' + item.email + '>' : item.email,
                item.group,
                function () { addRecipients(input, [item.email]); });
        });
        if (!list.childElementCount)
            renderRecipientSuggestionMessage(input, 'No matching email recipients found.');
    }

    function addRecipientSuggestion(input, title, detail, onSelect) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'fidelity-recipient-suggestion';
        button.setAttribute('role', 'option');
        const heading = document.createElement('strong');
        heading.textContent = title;
        button.appendChild(heading);
        if (detail) {
            const description = document.createElement('small');
            description.textContent = detail;
            button.appendChild(description);
        }
        button.addEventListener('click', onSelect);
        $(input.id + 'Suggestions').appendChild(button);
        showRecipientSuggestions(input);
    }

    function renderRecipientSuggestionMessage(input, message) {
        const list = $(input.id + 'Suggestions');
        list.replaceChildren();
        const item = document.createElement('div');
        item.className = 'fidelity-recipient-suggestion';
        item.textContent = message;
        list.appendChild(item);
        showRecipientSuggestions(input);
    }

    function showRecipientSuggestions(input) {
        $(input.id + 'Suggestions').hidden = false;
        input.setAttribute('aria-expanded', 'true');
    }

    function addRecipients(input, addresses, groupName) {
        const value = input.value;
        const separator = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
        const existing = separator < 0
            ? []
            : value.slice(0, separator).split(/[;,]/).map(function (item) {
                return item.trim();
            }).filter(Boolean);
        const unique = new Map();
        existing.concat(addresses).forEach(function (address) {
            unique.set(address.toLocaleLowerCase(), address);
        });
        input.value = unique.size ? Array.from(unique.values()).join('; ') + '; ' : '';
        if (input.id === 'mailTo') {
            selectedRecipientGroups.forEach(function (_, address) {
                if (!unique.has(address)) selectedRecipientGroups.delete(address);
            });
            addresses.forEach(function (address) {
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
        const addresses = new Set(
            splitEmails($('mailTo').value).map(function (address) {
                return address.toLocaleLowerCase();
            }));
        selectedRecipientGroups.forEach(function (_, address) {
            if (!addresses.has(address)) selectedRecipientGroups.delete(address);
        });
    }

    function closeRecipientSuggestions() {
        ['mailTo', 'mailCc'].forEach(function (id) {
            const input = $(id);
            const list = $(id + 'Suggestions');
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
            showMessage('Microsoft 365 connected. You can now send the Fidelity quote slip by email.', 'success');
        } catch (error) {
            button.textContent = 'Connect Microsoft 365';
            showMessage(error.message || 'Unable to connect Microsoft 365.');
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
            const result = await msal.acquireTokenSilent({
                account: account,
                scopes: ['User.Read', 'Mail.Send']
            });
            if (result && result.accessToken) return result.accessToken;
        } catch (error) {
            const result = await msal.acquireTokenPopup({
                account: account,
                scopes: ['User.Read', 'Mail.Send']
            });
            if (result && result.accessToken) return result.accessToken;
            throw new Error('Unable to obtain a Microsoft Graph access token.');
        }
        throw new Error('Unable to obtain a Microsoft Graph access token.');
    }

    async function resolveMsalInstance() {
        if (window.msalInstance && window.msalInstance.getAllAccounts)
            return window.msalInstance;
        if (!msalInitialization) {
            msalInitialization = (async function () {
                if (!window.msal || !window.msal.PublicClientApplication)
                    throw new Error('Microsoft sign-in library is unavailable. Reload the page and try again.');
                const config = window.OutlookGraphConfig;
                if (!config || !config.clientId || !config.tenantId)
                    throw new Error('Microsoft 365 configuration is unavailable.');
                const instance = new window.msal.PublicClientApplication({
                    auth: {
                        clientId: config.clientId,
                        authority: 'https://login.microsoftonline.com/' +
                            encodeURIComponent(config.tenantId),
                        redirectUri: window.location.origin
                    },
                    cache: { cacheLocation: 'sessionStorage' }
                });
                await instance.initialize();
                window.msalInstance = instance;
                return instance;
            }()).catch(function (error) {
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
        const message = $('mailMessage').value.trim();
        const formats = [];
        if ($('attachExcel').checked) formats.push('xlsx');
        if ($('attachPdf').checked) formats.push('pdf');
        const addresses = to.concat(cc);
        const invalid = addresses.find(function (address) {
            return !/^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/.test(address);
        });
        if (!to.length) return showMailError('Enter at least one recipient in the To field.');
        if (invalid) return showMailError('Enter a valid email address: ' + invalid);
        if (!subject) return showMailError('Enter an email subject.');
        if (!formats.length) return showMailError('Select at least one attachment.');
        const toAddresses = new Set(to.map(function (address) { return address.toLowerCase(); }));
        if (cc.some(function (address) { return toAddresses.has(address.toLowerCase()); }))
            return showMailError('An email address cannot be included in both To and CC.');

        const groupedRecipients = new Map();
        const individualRecipients = [];
        to.forEach(function (address) {
            const groupName = selectedRecipientGroups.get(address.toLocaleLowerCase());
            if (!groupName) {
                individualRecipients.push(address);
                return;
            }
            const groupKey = groupName.toLocaleLowerCase();
            if (!groupedRecipients.has(groupKey))
                groupedRecipients.set(groupKey, { addresses: [] });
            groupedRecipients.get(groupKey).addresses.push(address);
        });
        const deliveries = Array.from(groupedRecipients.values()).concat(
            individualRecipients.map(function (address) { return { addresses: [address] }; }));
        const totalDeliveries = deliveries.length + (cc.length ? 1 : 0);
        let sentDeliveries = 0;
        const button = $('sendEmail');
        button.disabled = true;
        button.textContent = 'Sending Mail...';
        setLoading(true, 'Preparing and sending Fidelity quote slip...');
        try {
            const accessToken = await getMicrosoftAccessToken();
            const files = await Promise.all(formats.map(fetchExport));
            const attachments = await Promise.all(files.map(async function (file) {
                return {
                    '@odata.type': '#microsoft.graph.fileAttachment',
                    name: file.name,
                    contentType: file.blob.type || contentTypeFor(file.name),
                    contentBytes: await blobToBase64(file.blob)
                };
            }));
            const totalBytes = attachments.reduce(function (total, attachment) {
                return total + Math.floor(attachment.contentBytes.length * 3 / 4);
            }, 0);
            if (totalBytes > 2.5 * 1024 * 1024)
                throw new Error('The selected attachments exceed 2.5 MB. Export fewer files and try again.');

            async function sendGraphMessage(toRecipients, ccRecipients, mailSubject, mailBody) {
                const response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: {
                        Authorization: 'Bearer ' + accessToken,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify({
                        message: {
                            subject: mailSubject,
                            body: { contentType: 'Text', content: mailBody },
                            toRecipients: toRecipients.map(function (address) {
                                return { emailAddress: { address: address } };
                            }),
                            ccRecipients: ccRecipients.map(function (address) {
                                return { emailAddress: { address: address } };
                            }),
                            attachments: attachments
                        },
                        saveToSentItems: true
                    })
                });
                if (!response.ok) {
                    const detail = (await response.text()).slice(0, 700);
                    throw new Error('Microsoft Graph sendMail failed (' + response.status + '): ' + detail);
                }
            }

            for (const delivery of deliveries) {
                await sendGraphMessage(delivery.addresses, cc, subject, message);
                sentDeliveries++;
            }
            if (cc.length) {
                const summaryMessage = message + '\n\nTo Recipients Summary:\n' + to.join('\n');
                await sendGraphMessage(
                    cc, [], subject + ' - To Recipients Summary', summaryMessage);
                sentDeliveries++;
            }
            closeMail();
            showMessage(
                'Fidelity RFQ email sent in ' + deliveries.length + ' group/individual message(s)' +
                (cc.length ? ', with a separate To-recipient summary sent to CC.' : '.'),
                'success');
        } catch (error) {
            const detail = error.message || 'Unable to send the Fidelity RFQ email.';
            const resultMessage = sentDeliveries
                ? 'Email delivery was partially completed (' + sentDeliveries + ' of ' +
                    totalDeliveries + ' messages sent). ' + detail +
                    ' Review recipients before retrying to avoid duplicate emails.'
                : detail;
            showMailError(resultMessage);
        } finally {
            button.disabled = false;
            button.textContent = 'Send Mail';
            setLoading(false);
        }
    }

    function splitEmails(value) {
        return value.trim().replace(/[;,]\s*$/, '').split(/[;,]/)
            .map(function (address) { return address.trim(); })
            .filter(Boolean);
    }

    function uniqueEmails(addresses) {
        const unique = new Map();
        addresses.forEach(function (address) {
            const normalized = address.toLocaleLowerCase();
            if (!unique.has(normalized)) unique.set(normalized, address);
        });
        return Array.from(unique.values());
    }

    function contentTypeFor(fileName) {
        const extension = fileName.split('.').pop().toLowerCase();
        return {
            xlsx: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
            doc: 'application/msword',
            pdf: 'application/pdf'
        }[extension] || 'application/octet-stream';
    }

    function blobToBase64(blob) {
        return new Promise(function (resolve, reject) {
            const reader = new FileReader();
            reader.onload = function () {
                resolve(String(reader.result).split(',')[1] || '');
            };
            reader.onerror = function () {
                reject(new Error('Unable to prepare an email attachment.'));
            };
            reader.readAsDataURL(blob);
        });
    }

    function showMailError(message) {
        $('mailError').textContent = message;
        $('mailError').hidden = false;
    }

    function showMessage(message, kind, title, showPopup) {
        const panel = $('pageMessage');
        panel.textContent = message;
        panel.hidden = !message;
        const messageKind = kind || 'error';
        panel.classList.toggle('error', messageKind === 'error');
        panel.classList.toggle('warning', messageKind === 'warning');
        panel.classList.toggle('success', messageKind === 'success');
        if (showPopup === false || !message) return;
        const popupTitle = title || (messageKind === 'success' ? 'Success' : 'Cannot Continue');
        if (window.Swal) {
            window.Swal.fire({
                icon: messageKind,
                title: popupTitle,
                text: message,
                confirmButtonColor: '#0739b8'
            });
        } else {
            window.alert(popupTitle + ': ' + message);
        }
    }

    function formatCurrency(value) {
        return new Intl.NumberFormat('en-IN', {
            style: 'currency',
            currency: 'INR',
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        }).format(Number(value || 0));
    }

    function formatDate(value) {
        if (!value) return '—';
        const date = new Date(value + 'T00:00:00');
        return Number.isNaN(date.valueOf()) ? value : date.toLocaleDateString('en-IN');
    }

    function setLoading(visible, message) {
        const progress = $('pageProgress');
        progress.hidden = !visible;
        progress.setAttribute('aria-busy', String(visible));
        if (visible) $('pageProgressText').textContent = message || 'Loading generated slip...';
        document.querySelector('main').setAttribute('aria-busy', String(visible));
    }

    function logout() {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        window.location.replace('/AdminLogin.html');
    }
}());
