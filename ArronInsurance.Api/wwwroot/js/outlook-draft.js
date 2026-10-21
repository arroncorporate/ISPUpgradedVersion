(function () {
    'use strict';

    const addressPattern = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
    const graphScope = 'https://graph.microsoft.com/Mail.ReadWrite';
    const outlookDraftsUrl = 'https://outlook.office.com/mail/drafts';
    const msalFallbackUrl = 'https://cdn.jsdelivr.net/npm/@azure/msal-browser@2.39.0/lib/msal-browser.min.js';
    const graphBaseUrl = 'https://graph.microsoft.com/v1.0';
    const simpleAttachmentLimit = 3 * 1024 * 1024;
    const uploadChunkSize = 320 * 1024;
    const maximumAttachmentSize = 150 * 1024 * 1024;
    let msalClient;
    let msalLoadPromise;

    function ensureMsalLoaded() {
        if (window.msal?.PublicClientApplication)
            return Promise.resolve();

        if (!msalLoadPromise) {
            msalLoadPromise = new Promise((resolve, reject) => {
                const script = document.createElement('script');
                script.src = msalFallbackUrl;
                script.async = true;
                script.onload = () => {
                    if (window.msal?.PublicClientApplication) {
                        resolve();
                        return;
                    }

                    reject(new Error('Microsoft sign-in could not load. Refresh the page and check the browser network or Content Security Policy settings.'));
                };
                script.onerror = () => reject(new Error(
                    'Microsoft sign-in could not load from either script source. Check that the production network and Content Security Policy allow the Microsoft and jsDelivr script hosts.'));
                document.head.appendChild(script);
            });
        }

        return msalLoadPromise;
    }
    async function getMsalClient() {
        if (msalClient) {
            return msalClient;
        }

        const config = window.OutlookGraphConfig;

        if (!config?.clientId || !config?.tenantId) {
            throw new Error(
                'Outlook Graph is not configured. Check outlook-graph-config.js.'
            );
        }

        await ensureMsalLoaded();

        msalClient = new window.msal.PublicClientApplication({
            auth: {
                clientId: config.clientId,
                authority: `https://login.microsoftonline.com/${encodeURIComponent(config.tenantId)}`,
                redirectUri: window.location.origin
            },
            cache: {
                cacheLocation: 'sessionStorage'
            }
        });

        await msalClient.initialize();

        return msalClient;
    }
    function getMsalClientOld() {
        if (msalClient)
            return msalClient;

        const config = window.OutlookGraphConfig;
        if (!config ||
            typeof config.clientId !== 'string' ||
            typeof config.tenantId !== 'string' ||
            !config.clientId ||
            !config.tenantId ||
            config.clientId.startsWith('REPLACE_') ||
            config.tenantId.startsWith('REPLACE_')) {
            throw new Error('Outlook Graph is not configured. Set the tenant ID and client ID in outlook-graph-config.js.');
        }
        if (!window.msal?.PublicClientApplication)
            throw new Error('Microsoft sign-in could not load. Refresh the page and try again.');

        msalClient = new window.msal.PublicClientApplication({
            auth: {
                clientId: config.clientId,
                authority: `https://login.microsoftonline.com/${encodeURIComponent(config.tenantId)}`,
                redirectUri: window.location.origin
            },
            cache: {
                cacheLocation: 'sessionStorage'
            }
        });
        return msalClient;
    }

    function areValidAddresses(addresses) {
        return splitAddresses(addresses).every(address => addressPattern.test(address));
    }

    function splitAddresses(addresses) {
        return String(addresses || '')
            .split(/[;,]/)
            .map(address => address.trim())
            .filter(Boolean);
    }

    function normalizeAddresses(addresses) {
        return splitAddresses(addresses).join(';');
    }

    function isInteractionRequired(error) {
        const errorCode = String(error?.errorCode || error?.code || '').toLowerCase();
        return errorCode === 'interaction_required' ||
            errorCode === 'login_required' ||
            errorCode === 'consent_required' ||
            errorCode === 'no_tokens_found';
    }

    async function acquireGraphAccessToken() {
        await ensureMsalLoaded();
        // const client = getMsalClient();
        const client = await getMsalClient();
        const accounts = client.getAllAccounts();
        const account = client.getActiveAccount() || (accounts.length === 1 ? accounts[0] : null);
        const request = {
            scopes: [graphScope],
            ...(account ? { account } : {})
        };

        if (account) {
            try {
                const response = await client.acquireTokenSilent(request);
                return response.accessToken;
            } catch (error) {
                if (!isInteractionRequired(error))
                    throw error;

                const response = await client.acquireTokenPopup(request);
                if (response.account)
                    client.setActiveAccount(response.account);
                return response.accessToken;
            }
        }

        const response = await client.loginPopup({
            scopes: [graphScope],
            ...(accounts.length > 1 ? { prompt: 'select_account' } : {})
        });
        if (response.account)
            client.setActiveAccount(response.account);
        return response.accessToken;
    }

    async function uploadAttachment(accessToken, messageId, attachment) {
        if (attachment.blob.size > maximumAttachmentSize)
            throw new Error(`${attachment.fileName} exceeds Outlook's 150 MB attachment limit.`);

        const messageUrl = `${graphBaseUrl}/me/messages/${encodeURIComponent(messageId)}`;
        if (attachment.blob.size <= simpleAttachmentLimit) {
            const bytes = new Uint8Array(await attachment.blob.arrayBuffer());
            let binary = '';
            const conversionChunkSize = 0x8000;
            for (let offset = 0; offset < bytes.length; offset += conversionChunkSize) {
                binary += String.fromCharCode(...bytes.subarray(offset, offset + conversionChunkSize));
            }

            const response = await fetch(`${messageUrl}/attachments`, {
                method: 'POST',
                headers: {
                    Authorization: `Bearer ${accessToken}`,
                    'Content-Type': 'application/json'
                },
                body: JSON.stringify({
                    '@odata.type': '#microsoft.graph.fileAttachment',
                    name: attachment.fileName,
                    contentType: attachment.contentType,
                    contentBytes: btoa(binary)
                })
            });
            if (!response.ok) {
                const error = await response.json().catch(() => null);
                throw new Error(error?.error?.message ||
                    `Outlook could not attach ${attachment.fileName} (${response.status}).`);
            }
            return;
        }

        const sessionResponse = await fetch(`${messageUrl}/attachments/createUploadSession`, {
            method: 'POST',
            headers: {
                Authorization: `Bearer ${accessToken}`,
                'Content-Type': 'application/json'
            },
            body: JSON.stringify({
                AttachmentItem: {
                    attachmentType: 'file',
                    name: attachment.fileName,
                    size: attachment.blob.size,
                    contentType: attachment.contentType
                }
            })
        });
        const session = await sessionResponse.json().catch(() => null);
        if (!sessionResponse.ok)
            throw new Error(session?.error?.message ||
                `Outlook could not start attaching ${attachment.fileName} (${sessionResponse.status}).`);
        if (typeof session?.uploadUrl !== 'string' || !session.uploadUrl)
            throw new Error(`Outlook did not return an upload URL for ${attachment.fileName}.`);

        for (let offset = 0; offset < attachment.blob.size; offset += uploadChunkSize) {
            const end = Math.min(offset + uploadChunkSize, attachment.blob.size);
            const response = await fetch(session.uploadUrl, {
                method: 'PUT',
                headers: {
                    'Content-Range': `bytes ${offset}-${end - 1}/${attachment.blob.size}`
                },
                body: attachment.blob.slice(offset, end)
            });
            if (!response.ok) {
                const error = await response.json().catch(() => null);
                throw new Error(error?.error?.message ||
                    `Outlook could not upload ${attachment.fileName} (${response.status}).`);
            }
        }
    }

    async function createOutlookDraft(accessToken, { to, cc, subject, body, attachments }) {
        const response = await fetch(
            'https://graph.microsoft.com/v1.0/me/messages?$select=id',
            {
                method: 'POST',
                headers: {
                    Authorization: `Bearer ${accessToken}`,
                    'Content-Type': 'application/json'
                },
                body: JSON.stringify({
                    subject: String(subject || '').trim(),
                    body: {
                        contentType: 'HTML',
                        content: formatMessageAsHtml(body)
                    },
                    toRecipients: splitAddresses(to).map(address => ({
                        emailAddress: { address }
                    })),
                    ccRecipients: splitAddresses(cc).map(address => ({
                        emailAddress: { address }
                    }))
                })
            });

        const responseText = await response.text();
        let result;
        if (responseText) {
            try {
                result = JSON.parse(responseText);
            } catch {
                throw new Error(`Outlook returned an unreadable response (${response.status}).`);
            }
        }

        if (!response.ok) {
            const message = result?.error?.message;
            throw new Error(message || `Outlook draft creation failed (${response.status}).`);
        }

        if (typeof result?.id !== 'string' || !result.id)
            throw new Error('Outlook created a draft but did not return its message ID, so attachments could not be added.');

        for (const attachment of attachments) {
            await uploadAttachment(accessToken, result.id, attachment);
        }

        const messageId = encodeURIComponent(result.id);
        const editUrl = new URL(`https://outlook.office.com/mail/deeplink/compose/${messageId}`);
        editUrl.searchParams.set('ItemID', result.id);
        editUrl.searchParams.set('exvsurl', '1');
        editUrl.searchParams.set('popoutv2', '1');
        return { url: editUrl.toString(), isDirectLink: true };
    }

    async function blobToBase64(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();

            reader.onload = () => {
                const result = reader.result;

                if (typeof result !== 'string') {
                    reject(new Error('Unable to read attachment.'));
                    return;
                }

                // Remove the data URL prefix; keep only the Base64 content.
                const commaIndex = result.indexOf(',');
                resolve(commaIndex >= 0 ? result.slice(commaIndex + 1) : result);
            };

            reader.onerror = () => {
                reject(new Error('Failed to convert attachment to Base64.'));
            };

            reader.readAsDataURL(blob);
        });
    }


    async function fetchDocument(url, loginId, fallbackFileName, token) {
        if (!token) {
            throw new Error('Login token is missing. Please log in again.');
        }

        const response = await fetch(url, {
            method: 'GET',
            headers: {
                Authorization: `Bearer ${token}`,
                'X-Login-Id': loginId
            }
        });

        if (!response.ok) {
            const errorBody = await response.json().catch(() => null);
            throw new Error(
                errorBody?.message ||
                errorBody?.title ||
                `Document download failed (${response.status}).`
            );
        }

        const blob = await response.blob();

        if (!blob.size) {
            throw new Error(`Downloaded document ${fallbackFileName} is empty.`);
        }

        const disposition = response.headers.get('Content-Disposition') || '';
        const encodedName = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
        const plainName = /filename="?([^";]+)"?/i.exec(disposition)?.[1];

        let fileName = fallbackFileName;

        if (encodedName) {
            try {
                fileName = decodeURIComponent(encodedName);
            } catch {
                fileName = fallbackFileName;
            }
        } else if (plainName) {
            fileName = plainName;
        }

        return {
            fileName,
            contentType: blob.type || 'application/octet-stream',
            blob
        };
    }

    async function fetchDocumentOld(url, loginId, fallbackFileName) {
        const response = await fetch(url, {
            headers: { 'X-Login-Id': loginId }
        });
        if (!response.ok) {
            const contentType = response.headers.get('Content-Type') || '';
            let message = '';
            if (contentType.includes('json')) {
                const problem = await response.json();
                message = problem.message || problem.detail || problem.title || '';
            } else {
                message = (await response.text()).trim();
            }
            throw new Error(message || `Document download failed (${response.status}).`);
        }

        const blob = await response.blob();
        if (blob.size === 0)
            throw new Error(`The generated file ${fallbackFileName} is empty.`);

        const fileName = getFileName(response, fallbackFileName);
        return {
            fileName,
            contentType: response.headers.get('Content-Type') || blob.type || 'application/octet-stream',
            blob
        };
    }

    function getFileName(response, fallbackFileName) {
        const disposition = response.headers.get('Content-Disposition') || '';
        const encodedName = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
        if (encodedName) {
            try {
                return decodeURIComponent(encodedName);
            } catch {
                return fallbackFileName;
            }
        }

        return /filename="?([^";]+)"?/i.exec(disposition)?.[1] || fallbackFileName;
    }

    function showDraftReady(attachments, draft, draftWindow) {
        let openedAutomatically = false;
        if (draftWindow && !draftWindow.closed) {
            try {
                draftWindow.opener = null;
                draftWindow.location.replace(draft.url);
                openedAutomatically = true;
            } catch {
                closeDraftWindow(draftWindow);
            }
        }

        if (window.Swal) {
            const attachmentCount = attachments.length;
            void window.Swal.fire({
                icon: 'success',
                title: 'Draft saved',
                text: openedAutomatically
                    ? `Your draft is saved with ${attachmentCount} attachment${attachmentCount === 1 ? '' : 's'}. Outlook opened in a new tab.`
                    : undefined,
                width: 420,
                padding: '1.25rem',
                showConfirmButton: false,
                showCancelButton: true,
                cancelButtonText: 'Close',
                cancelButtonColor: '#6c757d',
                html: openedAutomatically
                    ? undefined
                    : `<p>Your draft is saved with ${attachmentCount} attachment${attachmentCount === 1 ? '' : 's'}.</p><a id="outlookDraftLink" href="#" target="_blank" rel="noopener noreferrer" style="display:inline-block;margin-top:8px;padding:8px 14px;border-radius:4px;background:#2a6ab1;color:#fff;text-decoration:none">Open draft in Outlook</a>`,
                didOpen: popup => {
                    const container = window.Swal.getContainer();
                    if (container)
                        container.style.zIndex = '2000003';

                    const link = popup.querySelector('#outlookDraftLink');
                    if (link)
                        link.href = draft.url;
                }
            });
            return;
        }

        if (window.confirm(
            `Your draft is saved with ${attachments.length} attachment(s).`)) {
            if (!openedAutomatically)
                window.location.assign(draft.url);
        }
    }

    function normalizeMessage(message) {
        return String(message || '')
            .replace(/\r\n/g, '\n')
            .replace(/\r/g, '\n')
            .split('\n')
            .map(line => line.trim())
            .join('\n')
            .trim();
    }

    function escapeHtml(value) {
        return value.replace(/[&<>"']/g, character => ({
            '&': '&amp;',
            '<': '&lt;',
            '>': '&gt;',
            '"': '&quot;',
            "'": '&#39;'
        })[character]);
    }

    function formatMessageAsHtml(message) {
        const lines = normalizeMessage(message).split('\n');
        const blocks = [];
        let paragraph = [];
        let list = [];

        const flushParagraph = () => {
            if (!paragraph.length)
                return;

            blocks.push(`<p style="margin:0 0 12px">${paragraph.map(escapeHtml).join('<br>')}</p>`);
            paragraph = [];
        };
        const flushList = () => {
            if (!list.length)
                return;

            blocks.push(`<ul style="margin:0 0 12px;padding-left:24px">${list.map(item =>
                `<li>${escapeHtml(item)}</li>`).join('')}</ul>`);
            list = [];
        };

        for (const line of lines) {
            if (!line) {
                flushParagraph();
                flushList();
                continue;
            }

            const bullet = /^[-*•]\s+(.+)$/.exec(line);
            if (bullet) {
                flushParagraph();
                list.push(bullet[1]);
            } else {
                flushList();
                paragraph.push(line);
            }
        }

        flushParagraph();
        flushList();
        return `<div style="font-family:Arial,sans-serif;font-size:11pt;color:#222;text-align:left">${blocks.join('')}</div>`;
    }

    function openDraftWindow() {
        const draftWindow = window.open('about:blank', '_blank');
        if (!draftWindow)
            return null;

        draftWindow.document.title = 'Preparing Outlook draft';
        draftWindow.document.body.textContent = 'Preparing your Outlook draft and attachments...';
        return draftWindow;
    }

    function closeDraftWindow(draftWindow) {
        if (draftWindow && !draftWindow.closed)
            draftWindow.close();
    }

    window.OutlookDraft = Object.freeze({
        acquireGraphAccessToken,
        areValidAddresses,
        closeDraftWindow,
        createOutlookDraft,
        fetchDocument,
        openDraftWindow,
        showDraftReady
    });
})();
