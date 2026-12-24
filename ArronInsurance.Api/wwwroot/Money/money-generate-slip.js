(function () {
    'use strict';

    let quotation = null;
    let msalInitialization = null;
    const recipientSearch = new Map();
    const recipientCache = new Map();
    const selectedRecipientGroups = new Map();
    const pageParams = new URLSearchParams(window.location.search);

    if (pageParams.has('locationId')) {
        pageParams.delete('locationId');
        const query = pageParams.toString();
        window.history.replaceState(
            null,
            '',
            window.location.pathname + (query ? '?' + query : '') + window.location.hash);
    }

    document.addEventListener('DOMContentLoaded', function () {
        const loginName = sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID');
        if (loginName) $('welcomeUser').textContent = 'Welcome ' + loginName;
        $('logoutBtn').addEventListener('click', logout);
        $('printSlip').addEventListener('click', function () { window.print(); });
        document.querySelectorAll('[data-export-format]').forEach(function (button) {
            button.addEventListener('click', function () { void exportSlip(button); });
        });
        $('openMail').addEventListener('click', openMail);
        $('closeMail').addEventListener('click', closeMail);
        $('cancelMail').addEventListener('click', closeMail);
        $('connectMicrosoft365Button').addEventListener('click', function () {
            void connectMicrosoft365();
        });
        $('emailForm').addEventListener('submit', function (event) { void sendEmail(event); });
        $('mailAttachmentList').addEventListener('click', removeAttachment);
        ['mailTo', 'mailCc'].forEach(function (id) {
            $(id).addEventListener('input', function (event) {
                if (id === 'mailTo') updateSelectedRecipientGroups();
                searchRecipients(event);
            });
        });
        document.addEventListener('click', function (event) {
            if (!event.target.closest('.money-recipient-wrap')) closeRecipientSuggestions();
        });
        $('mailOverlay').addEventListener('click', function (event) {
            if (event.target === $('mailOverlay')) closeMail();
        });
        document.addEventListener('keydown', function (event) {
            if (event.key === 'Escape' && !$('mailOverlay').hidden) closeMail();
        });
        document.querySelectorAll('.money-slip-section-head').forEach(function (button) {
            button.addEventListener('click', function () {
                const section = button.closest('.money-slip-section');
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
            headers.Authorization = /^\s*Bearer\s/i.test(token)
                ? token.trim()
                : 'Bearer ' + token.trim();
        }
        const assignedLocation = sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') || '';
        if (/^\d+$/.test(assignedLocation || '')) {
            headers['X-Location-Id'] = assignedLocation;
        }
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
            let message = 'Request failed (' + response.status + ').';
            try {
                const problem = await response.json();
                message = problem.message || problem.title || message;
            } catch (error) {
                console.warn('Unable to parse the Money API error response.', error);
            }
            throw new Error(message);
        }
        return response.status === 204 ? null : response.json();
    }

    async function loadSlip() {
        setLoading(true, 'Loading generated slip...');
        try {
            const params = new URLSearchParams(window.location.search);
            const viewOnly = params.get('viewOnly') === '1';
            const quoteId = Number(params.get('quoteId') || 0);
            const quotationId = Number(params.get('quotationId') || 0);
            if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
                !Number.isSafeInteger(quotationId) || quotationId <= 0) {
                throw new Error('A valid quoteId and quotationId are required to view a Money slip.');
            }
            if (viewOnly) {
                const registerUrl = new URL('view-quotation-money.html', window.location.href);
                $('backToQuote').href = registerUrl.href;
                document.querySelector('.money-slip-heading h1').textContent = 'VIEW QUOTATION';
                $('backToQuote').textContent = 'Back to Register';
            } else {
                const calculationUrl = new URL('money-calc.html', window.location.href);
                calculationUrl.searchParams.set('quoteId', String(quoteId));
                calculationUrl.searchParams.set('quotationId', String(quotationId));
                $('backToQuote').href = calculationUrl.href;
            }

            const loadedQuotation = await api(
                '/api/money/quotations/get/' + quoteId + '/' + quotationId);
            if (Number(loadedQuotation.quoteId) !== quoteId ||
                Number(loadedQuotation.quotationId) !== quotationId) {
                throw new Error('The quotation reference does not match the requested Money quotation.');
            }
            quotation = loadedQuotation;
            if (!viewOnly && String(quotation.status).toLowerCase() !== 'generated') {
                throw new Error('This quotation has not been generated. Generate it from the calculation page first.');
            }
            const companiesResult = await api('/api/common/insurance-companies');
            const companies = Array.isArray(companiesResult)
                ? companiesResult
                : companiesResult && companiesResult.data;
            if (!Array.isArray(companies)) {
                throw new Error('The insurance company lookup returned an unexpected response.');
            }
            const company = companies.find(function (entry) {
                return Number(entry.id === undefined ? entry.Id : entry.id) ===
                    Number(quotation.insuranceCompanyId);
            });
            if (!company) throw new Error('The quotation insurance company is no longer available.');
            renderSlip(quotation, company.companyName === undefined
                ? company.CompanyName
                : company.companyName);

            $('slipSubtitle').textContent = 'Review quotation ' + quotation.quoteNumber +
                (viewOnly ? '.' : ' and prepare the insurance slip.');
            document.title = 'Money Insurance - ' + quotation.quoteNumber;
            $('slipCard').hidden = false;
            document.querySelectorAll('.money-slip-section').forEach(function (section) {
                section.hidden = false;
            });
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

    function renderSlip(quote, companyName) {
        renderRows('clientContent', [
            ['Quotation Number', quote.quoteNumber],
            ['Name of the Insured', quote.insuredName],
            ['Co-Insured', quote.coInsured],
            ['Insured Address', quote.insuredAddress],
            ['Insurance Company', companyName],
            ['Policy Period', formatDate(quote.inceptionDate) + ' to ' + formatDate(quote.expiryDate)],
            ['Nature of Work', quote.natureOfWork],
            ['Tolls Covered', quote.tollsCovered],
            ['Risk Location', quote.riskLocation],
            ['Total Sum Insured', formatCurrency(
                (Number(quote.singleDayLimit) || 0) +
                (Number(quote.annualTransitLimit) || 0) +
                (Number(quote.safeLimit) || 0) +
                (Number(quote.tillLimit) || 0))],
            ['Net Premium', formatCurrency(quote.netPremium)]
        ]);
        renderRows('coverageContent', [
            ['Single Day Cash Carrying Limit', coverageValue(quote.singleDayAddress, quote.singleDayLimit)],
            ['Section I - Cash in Transit', coverageValue(quote.transitAddress, quote.annualTransitLimit)],
            ['Section II - Cash in Safe', coverageValue(quote.safeAddress, quote.safeLimit)],
            ['Section II - Money in Till', coverageValue(quote.tillAddress, quote.tillLimit)],
            ['Excess', quote.excess]
        ]);
        renderRows('notesContent', [
            ['Notes', quote.notes]
        ]);
    }

    function renderRows(containerId, rows) {
        const container = $(containerId);
        container.replaceChildren();
        rows.forEach(function (row, index) {
            const element = document.createElement('div');
            element.className = 'money-slip-row';
            if (row[2]) element.classList.add(row[2]);
            const number = document.createElement('span');
            number.className = 'money-slip-row-number';
            number.textContent = String(index + 1);
            const heading = document.createElement('strong');
            heading.textContent = row[0];
            const value = document.createElement('span');
            value.className = 'money-slip-row-value';
            value.textContent = row[1] === null || row[1] === undefined || row[1] === ''
                ? '—'
                : String(row[1]);
            element.append(number, heading, value);
            container.appendChild(element);
        });
    }

    function coverageValue(address, amount) {
        return 'Address: ' + (address || '—') + '\nSum Insured: ' + formatCurrency(amount);
    }

    function updateSectionNumbers() {
        document.querySelectorAll(
            '.money-slip-section:not([hidden]) .money-slip-section-head b')
            .forEach(function (number, index) {
                number.textContent = String(index + 1);
            });
    }

    function formatCurrency(value) {
        return new Intl.NumberFormat('en-IN', {
            style: 'currency',
            currency: 'INR',
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        }).format(Number(value) || 0);
    }

    function formatDate(value) {
        if (!value) return '';
        const parts = String(value).slice(0, 10).split('-');
        return parts.length === 3 ? parts[2] + '.' + parts[1] + '.' + parts[0] : String(value);
    }

    async function exportSlip(button) {
        if (!quotation) return;
        const format = button.dataset.exportFormat;
        button.disabled = true;
        setLoading(true, 'Preparing ' + format.toUpperCase() + ' slip...');
        try {
            const file = await fetchExport(format);
            const link = document.createElement('a');
            const objectUrl = URL.createObjectURL(file.blob);
            link.href = objectUrl;
            link.download = file.name;
            document.body.appendChild(link);
            link.click();
            link.remove();
            URL.revokeObjectURL(objectUrl);
        } catch (error) {
            showMessage(error.message);
        } finally {
            button.disabled = false;
            setLoading(false);
        }
    }

    async function fetchExport(format) {
        const response = await fetch(
            '/api/money/quotations/' + quotation.quoteId + '/' + quotation.quotationId +
            '/export?format=' + encodeURIComponent(format),
            { headers: authHeaders() });
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        if (!response.ok) {
            let message = 'Unable to export the quotation (' + response.status + ').';
            try {
                const problem = await response.json();
                message = problem.message || problem.title || message;
            } catch (error) {
                console.warn('Unable to parse the Money export error response.', error);
            }
            throw new Error(message);
        }
        const blob = await response.blob();
        const disposition = response.headers.get('Content-Disposition') || '';
        const match = /filename\*?=(?:UTF-8''|")?([^";]+)/i.exec(disposition);
        const extension = format === 'doc' ? 'doc' : format;
        const name = match
            ? decodeURIComponent(match[1].replace(/"/g, ''))
            : 'Money_' + quotation.quoteNumber + '.' + extension;
        return { blob: blob, name: name };
    }

    function openMail() {
        if (!quotation) return;
        $('mailError').hidden = true;
        $('mailError').textContent = '';
        $('mailSubject').value = 'Money Insurance Slip - ' + quotation.quoteNumber;
        if (!$('attachExcel').checked && !$('attachPdf').checked) {
            $('attachExcel').checked = true;
            $('attachPdf').checked = true;
        }
        renderMailAttachments();
        $('mailOverlay').hidden = false;
        $('mailError').hidden = true;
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
        $('mailError').hidden = true;
    }

    function renderMailAttachments() {
        const container = $('mailAttachmentList');
        container.replaceChildren();
        [
            { checkboxId: 'attachExcel', format: 'xlsx', label: 'Excel' },
            { checkboxId: 'attachPdf', format: 'pdf', label: 'PDF' }
        ].filter(function (item) {
            return $(item.checkboxId).checked;
        }).forEach(function (item) {
            const row = document.createElement('div');
            row.className = 'money-mail-attachment-row';
            const icon = document.createElement('span');
            icon.className = 'money-mail-attachment-icon';
            icon.setAttribute('aria-hidden', 'true');
            icon.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M21.4 11.1 12.2 20.3a6 6 0 0 1-8.5-8.5l9.2-9.2a4 4 0 0 1 5.7 5.7l-9.2 9.2a2 2 0 0 1-2.8-2.8l8.5-8.5"/></svg>';
            const name = document.createElement('span');
            name.className = 'money-mail-attachment-name';
            name.textContent = 'Money_' + quotation.quoteNumber + '.' + item.format;
            const remove = document.createElement('button');
            remove.className = 'money-mail-attachment-remove';
            remove.type = 'button';
            remove.dataset.attachmentCheckbox = item.checkboxId;
            remove.setAttribute('aria-label', 'Remove ' + item.label + ' attachment');
            remove.textContent = '\u00D7';
            row.append(icon, name, remove);
            container.appendChild(row);
        });
        if (!container.childElementCount) {
            const empty = document.createElement('div');
            empty.className = 'money-mail-attachment-empty';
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
                    renderRecipientSuggestionMessage(input,
                        error.message + ' You can still type an email address manually.');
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
        button.className = 'money-recipient-suggestion';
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
        item.className = 'money-recipient-suggestion';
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
            showMessage('Microsoft 365 connected. You can now send the Money slip by email.', 'success');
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
        if (window.msalInstance && window.msalInstance.getAllAccounts) return window.msalInstance;
        if (!msalInitialization) {
            msalInitialization = (async function () {
                if (!window.msal || !window.msal.PublicClientApplication) {
                    throw new Error('Microsoft sign-in library is unavailable. Reload the page and try again.');
                }
                const config = window.OutlookGraphConfig;
                if (!config || !config.clientId || !config.tenantId) {
                    throw new Error('Microsoft 365 configuration is unavailable.');
                }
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
        if (cc.some(function (address) {
            return to.some(function (recipient) {
                return recipient.toLowerCase() === address.toLowerCase();
            });
        })) return showMailError('An email address cannot be included in both To and CC.');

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
        setLoading(true, 'Preparing and sending Money Insurance slip...');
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
            const byteCount = attachments.reduce(function (total, attachment) {
                return total + Math.floor(attachment.contentBytes.length * 3 / 4);
            }, 0);
            if (byteCount > 2.5 * 1024 * 1024) {
                throw new Error('The selected attachments exceed 2.5 MB. Export fewer files and try again.');
            }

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
                'Money Insurance slip email sent in ' + deliveries.length + ' group/individual message(s)' +
                (cc.length ? ', with a separate To-recipient summary sent to CC.' : '.'),
                'success');
        } catch (error) {
            const detail = error.message || 'Unable to send the Money Insurance slip email.';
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
            const normalized = address.toLowerCase();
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

    function showMessage(message, kind) {
        const panel = $('pageMessage');
        panel.textContent = message;
        panel.hidden = !message;
        panel.classList.toggle('success', kind === 'success');
        if (!message || !window.Swal) return;
        void window.Swal.fire({
            title: kind === 'success' ? 'Success' : 'Cannot Continue',
            text: message,
            icon: kind === 'success' ? 'success' : 'error'
        });
    }

    function setLoading(visible, text) {
        const progress = $('pageProgress');
        progress.hidden = !visible;
        progress.setAttribute('aria-busy', String(visible));
        if (text) $('pageProgressText').textContent = text;
    }

    function logout() {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        window.location.replace('/AdminLogin.html');
    }
}());
