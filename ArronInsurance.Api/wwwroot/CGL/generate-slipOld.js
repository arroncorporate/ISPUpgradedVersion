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

    function openEmailDialog() {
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


    async function sendEmail(event) {
        event.preventDefault();

        const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
        const cc = $('mailCc').value.trim().replace(/[;,]\s*$/, '');
        const subject = $('mailSubject').value.trim();
        const message = $('mailMessage').value;

        if (!to) {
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
        const allAddresses = [...to.split(/[;,]/), ...cc.split(/[;,]/)]
            .map(email => email.trim())
            .filter(Boolean);

        if (!allAddresses.every(email => validEmail.test(email))) {
            showEmailError('Please enter valid email addresses in To and CC.');
            return;
        }

        // Open a tab immediately to avoid popup blocking.
        const outlookWindow = window.open('about:blank', '_blank');

        if (!outlookWindow) {
            showEmailError(
                'Outlook could not be opened. Please allow pop-ups for this site.'
            );
            return;
        }

        const button = $('sendEmail');
        button.disabled = true;
        button.textContent = 'Preparing Outlook...';
        showEmailError('');

        try {
            // 1. Ensure MSAL is configured.
            if (!window.msal || !window.msalReady) {
                throw new Error(
                    'MSAL is not configured on this page. Load MSAL and msal-config.js first.'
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

                if (account) {
                    msal.setActiveAccount(account);
                }
            }

            if (!account) {
                throw new Error('Microsoft 365 sign-in was not completed.');
            }

            // 2. Acquire Microsoft Graph token.
            let tokenResult;

            try {
                tokenResult = await msal.acquireTokenSilent({
                    account,
                    scopes: ['User.Read', 'Mail.ReadWrite']
                });
            } catch (error) {
                tokenResult = await msal.acquireTokenPopup({
                    account,
                    scopes: ['User.Read', 'Mail.ReadWrite']
                });
            }

            const accessToken = tokenResult && tokenResult.accessToken;

            if (!accessToken) {
                throw new Error('Unable to obtain Microsoft Graph access token.');
            }

            const graphHeaders = {
                Authorization: 'Bearer ' + accessToken,
                'Content-Type': 'application/json'
            };

            // 3. Normalize To and CC recipients.
            const normalizeEmails = value =>
                value.split(/[;,]/).map(email => email.trim()).filter(Boolean);

            const toEmails = normalizeEmails(to);
            let ccEmails = normalizeEmails(cc);

            const toSet = new Set(toEmails.map(email => email.toLowerCase()));

            ccEmails = ccEmails.filter(
                email => !toSet.has(email.toLowerCase())
            );

            // 4. Download files from the existing JWT-protected CGL API.
            async function getCglFile(format) {
                const url =
                    `/api/cgl/slips/${quoteId}/export` +
                    `?quotationId=${encodeURIComponent(quotationId)}` +
                    `&format=${encodeURIComponent(format)}`;

                const jwt = sessionStorage.getItem('authToken') || '';

                if (!jwt || !loginId) {
                    throw new Error('Your application session has expired. Please log in again.');
                }

                const response = await fetch(url, {
                    method: 'GET',
                    headers: {
                        'X-Login-Id': loginId,
                        Authorization: `Bearer ${jwt}`
                    }
                });

                if (!response.ok) {
                    const result = await response.json().catch(() => null);

                    throw new Error(
                        result?.message ||
                        result?.title ||
                        `${format.toUpperCase()} generation failed (${response.status}).`
                    );
                }

                const blob = await response.blob();

                if (!blob.size) {
                    throw new Error(`${format.toUpperCase()} file is empty.`);
                }

                const defaultExtension = format === 'xlsx' ? 'xlsx' : 'pdf';

                return {
                    name: getExportFileName(response, defaultExtension),
                    contentType: format === 'xlsx'
                        ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                        : 'application/pdf',
                    blob
                };
            }

            const files = [
                await getCglFile('xlsx'),
                await getCglFile('pdf')
            ];

            // Simple Graph attachment endpoint: maximum 3 MB per file.
            const maxAttachmentSize = 3 * 1024 * 1024;

            for (const file of files) {
                if (file.blob.size > maxAttachmentSize) {
                    throw new Error(
                        `${file.name} exceeds 3 MB. A Graph upload-session flow is required.`
                    );
                }
            }

            // 5. Create the Outlook draft with recipients and message.
            const draftResponse = await fetch(
                'https://graph.microsoft.com/v1.0/me/messages',
                {
                    method: 'POST',
                    headers: graphHeaders,
                    body: JSON.stringify({
                        subject,
                        body: {
                            contentType: 'Text',
                            content: message
                        },
                        toRecipients: toEmails.map(address => ({
                            emailAddress: { address }
                        })),
                        ccRecipients: ccEmails.map(address => ({
                            emailAddress: { address }
                        }))
                    })
                }
            );

            if (!draftResponse.ok) {
                throw new Error(
                    `Draft creation failed (${draftResponse.status}): ` +
                    await draftResponse.text()
                );
            }

            const draft = await draftResponse.json();

            if (!draft.id) {
                throw new Error('Outlook did not return the email draft ID.');
            }

            // 6. Convert a file Blob to Base64.
            function blobToBase64(blob) {
                return new Promise((resolve, reject) => {
                    const reader = new FileReader();

                    reader.onload = () => {
                        const dataUrl = reader.result;
                        resolve(dataUrl.substring(dataUrl.indexOf(',') + 1));
                    };

                    reader.onerror = () =>
                        reject(new Error('Unable to read attachment.'));

                    reader.readAsDataURL(blob);
                });
            }

            // 7. Attach Excel and PDF to the saved draft.
            for (const file of files) {
                const attachmentResponse = await fetch(
                    'https://graph.microsoft.com/v1.0/me/messages/' +
                    encodeURIComponent(draft.id) + '/attachments',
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
                        `Draft created, but ${file.name} could not be attached: ` +
                        await attachmentResponse.text()
                    );
                }
            }

            // 8. Open the saved message using Outlook's compose deep link.
            // Outlook may not support reopening an existing draft in compose
            // mode through this URL in every account/version.
            closeEmailDialog();

            const composeUrl =
                'https://outlook.office.com/mail/deeplink/compose/' +
                encodeURIComponent(draft.id);

            outlookWindow.location.replace(composeUrl);

            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'info',
                    title: 'Email Prepared',
                    text:
                        'Excel and PDF have been attached to the saved email. ' +
                        'Check the Outlook window before clicking Send.',
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                showMessage(
                    'Email prepared. Verify the Outlook window before sending.',
                    true
                );
            }
        } catch (error) {
            console.error('CGL Outlook compose error:', error);

            if (!outlookWindow.closed) {
                outlookWindow.close();
            }

            showEmailError(
                error.message || 'Unable to prepare the Outlook email.'
            );
        } finally {
            button.disabled = false;
            button.textContent = 'Send Mail';
        }
    }


    async function sendEmailold(event) {
        event.preventDefault();

        const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
        const cc = $('mailCc').value.trim().replace(/[;,]\s*$/, '');
        const subject = $('mailSubject').value.trim();
        const message = $('mailMessage').value;

        if (!to) {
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
        const allAddresses = [...to.split(/[;,]/), ...cc.split(/[;,]/)]
            .map(email => email.trim())
            .filter(Boolean);

        if (!allAddresses.every(email => validEmail.test(email))) {
            showEmailError('Please enter valid email addresses in To and CC.');
            return;
        }

        // Open synchronously from the user's click to avoid popup blocking.
        const outlookWindow = window.open('about:blank', '_blank');

        if (!outlookWindow) {
            showEmailError(
                'Outlook could not be opened. Please allow pop-ups for this site.'
            );
            return;
        }

        const button = $('sendEmail');
        button.disabled = true;
        button.textContent = 'Preparing Outlook...';
        showEmailError('');

        try {
            const token = sessionStorage.getItem('authToken') || '';

            if (!token || !loginId) {
                outlookWindow.close();
                window.location.replace('/AdminLogin.html');
                return;
            }

            // Download both documents through the existing JWT-protected API.
            await downloadSlipForOutlook('xlsx', token);
            await new Promise(resolve => setTimeout(resolve, 500));

            await downloadSlipForOutlook('pdf', token);


            // const outlookUrl = new URL(
            //     'https://outlook.office.com/mail/deeplink/compose'
            // );

            // outlookUrl.searchParams.set(
            //     'to',
            //     to.replace(/[;,]\s*/g, ',')
            // );

            // if (cc) {
            //     outlookUrl.searchParams.set(
            //         'cc',
            //         cc.replace(/[;,]\s*/g, ',')
            //     );
            // }

            // outlookUrl.searchParams.set('subject', subject);
            // outlookUrl.searchParams.set('body', message.replace(/\r?\n/g, '\r\n'));

            // outlookWindow.location.href = outlookUrl.toString();


            const outlookBaseUrl =
                'https://outlook.office.com/mail/deeplink/compose';

            const outlookTo = to.replace(/[;,]\s*/g, ',');
            const outlookCc = cc.replace(/[;,]\s*/g, ',');

            // Normalize line endings and remove accidental whitespace.
            const cleanMessage = message
                .replace(/\r\n/g, '\n')
                .replace(/\r/g, '\n')
                .replace(/[ \t]+\n/g, '\n')
                .trim();

            const params = [
                'to=' + encodeURIComponent(outlookTo),
                'subject=' + encodeURIComponent(subject),
                'body=' + encodeURIComponent(cleanMessage)
            ];

            if (outlookCc) {
                params.push('cc=' + encodeURIComponent(outlookCc));
            }

            const outlookUrl = outlookBaseUrl + '?' + params.join('&');

            outlookWindow.location.replace(outlookUrl);



            closeEmailDialog();

            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'info',
                    title: 'Outlook Draft Prepared',
                    html:
                        'The Excel and PDF files have been downloaded. ' +
                        'In Outlook, attach both files, review the email, ' +
                        'and click Send.',
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                showMessage(
                    'Outlook opened. Attach the downloaded Excel and PDF files before sending.',
                    true
                );
            }
        } catch (error) {
            if (!outlookWindow.closed) {
                outlookWindow.close();
            }

            showEmailError(
                error.message || 'Unable to prepare the Outlook draft.'
            );
        } finally {
            button.disabled = false;
            button.textContent = 'Send Mail';
        }
    }

    async function downloadSlipForOutlook(format, token) {
        const url =
            `/api/cgl/slips/${quoteId}/export` +
            `?quotationId=${encodeURIComponent(quotationId)}` +
            `&format=${encodeURIComponent(format)}`;

        const response = await fetch(url, {
            method: 'GET',
            headers: {
                'X-Login-Id': loginId,
                'Authorization': `Bearer ${token}`
            }
        });

        if (!response.ok) {
            const body = await response.json().catch(() => null);

            throw new Error(
                body?.message ||
                body?.title ||
                `${format.toUpperCase()} download failed (${response.status}).`
            );
        }

        const blob = await response.blob();

        if (!blob.size) {
            throw new Error(`${format.toUpperCase()} file is empty.`);
        }

        const objectUrl = URL.createObjectURL(blob);
        const link = document.createElement('a');

        link.href = objectUrl;
        link.download = getExportFileName(response, format);

        document.body.appendChild(link);
        link.click();
        link.remove();

        window.setTimeout(() => URL.revokeObjectURL(objectUrl), 10000);
    }


    async function sendEmailOld(event) {
        event.preventDefault();
        const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
        const subject = $('mailSubject').value.trim();
        if (!to) {
            showEmailError('Enter at least one recipient or select a group.');
            $('mailTo').focus();
            return;
        }
        if (!subject) {
            showEmailError('Subject is required.');
            $('mailSubject').focus();
            return;
        }

        const button = $('sendEmail');
        button.disabled = true;
        button.textContent = 'Sending...';
        showEmailError('');
        try {
            const result = await request(
                `/api/cgl/slips/${quoteId}/email?quotationId=${quotationId}`,
                {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({
                        to,
                        cc: $('mailCc').value.trim(),
                        subject,
                        message: $('mailMessage').value
                    })
                });
            closeEmailDialog();
            if (window.Swal) {
                await window.Swal.fire({
                    icon: 'success',
                    title: 'Mail Sent!',
                    text: result.message || 'Quotation email sent successfully.',
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                showMessage(result.message || 'Quotation email sent successfully.', true);
            }
        } catch (error) {
            showEmailError(error.message);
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
