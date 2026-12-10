(function () {
    'use strict';

    const $ = id => document.getElementById(id);

    const state = {
        userId: Number(
            sessionStorage.getItem('loginId') ||
            sessionStorage.getItem('OTPUserID') ||
            0
        ),

        loginType: Number(
            sessionStorage.getItem('loginType') ||
            sessionStorage.getItem('TempLoginType') ||
            0
        ),

        locationId: Number(
            sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') ||
            0
        )
    };

    // =========================================================
    // JWT AUTHENTICATION
    // =========================================================

    function getAuthToken() {
        return sessionStorage.getItem('authToken') || '';
    }

    function getAuthHeaders(additionalHeaders = {}) {
        const token = getAuthToken();

        return {
            ...additionalHeaders,
            ...(token
                ? { 'Authorization': `Bearer ${token}` }
                : {})
        };
    }

    // =========================================================
    // AUTO LOGOUT WHEN JWT EXPIRES
    // =========================================================

    function autoLogoutOnTokenExpiry() {

        const token = getAuthToken();

        if (!token) {
            return;
        }

        try {
            const payload = JSON.parse(
                atob(token.split('.')[1])
            );

            const expiryTime = payload.exp * 1000;
            const remainingTime = expiryTime - Date.now();

            if (remainingTime <= 0) {
                sessionStorage.clear();
                window.location.replace('/AdminLogin.html');
                return;
            }

            setTimeout(function () {
                sessionStorage.clear();
                window.location.replace('/AdminLogin.html');
            }, remainingTime);

        } catch (error) {
            console.error("Invalid JWT token.", error);

            sessionStorage.clear();
            window.location.replace('/AdminLogin.html');
        }
    }


    // =========================================================
    // PORTAL NOTIFICATIONS
    // =========================================================


    async function loadNotifications() {

        const notificationList = $('notificationList');
        const notificationCount = $('notificationCount');

        if (!notificationList || !notificationCount) {
            return;
        }

        try {

            notificationList.textContent = 'Loading notifications...';

            const response = await fetch('/api/portal/notifications', {
                method: 'GET',
                headers: getAuthHeaders(),
                cache: 'no-store'
            });

            const result = await response.json();

            if (!response.ok || result.success === false) {
                throw new Error(result.message || 'Unable to load notifications.');
            }

            // const notifications = Array.isArray(result.data)
            //     ? result.data.filter(x => !(x.isRead ?? x.IsRead ?? false))
            //     : [];

            const notifications = Array.isArray(result.data)
                ? result.data
                : [];

            const unreadCount = notifications.length;

            notificationCount.textContent =
                unreadCount > 99 ? '99+' : unreadCount;

            notificationCount.style.display =
                unreadCount > 0 ? 'flex' : 'none';

            if (notifications.length === 0) {
                notificationList.innerHTML =
                    '<div class="notification-empty">No notifications available.</div>';
                return;
            }

            notificationList.innerHTML = notifications.map(item => {

                const responseId = Number(item.responseId || item.ResponseId || 0);

                const notificationId = Number(
                    item.notificationId || item.NotificationId || 0
                );

                const title =
                    item.notificationTitle ||
                    item.NotificationTitle ||
                    'Notification';

                const message =
                    item.notificationMessage ||
                    item.NotificationMessage ||
                    '';

                const isRead = item.isRead ?? item.IsRead ?? false;

                // ==========================================
                // QUERY NOTIFICATION - SEPARATE RENDERING
                // ==========================================

                const isQueryNotification =
                    item.isQueryNotification === true ||
                    item.IsQueryNotification === true ||
                    /query/i.test(`${title} ${message}`);

                if (isQueryNotification) {

                    const insurer =
                        item.insuranceCompanyName ||
                        item.InsuranceCompanyName ||
                        'Insurance Company';

                    const product =
                        item.productCode ||
                        item.ProductCode ||
                        '';

                    const rfqNumber =
                        item.rfqNumber ||
                        item.RFQNumber ||
                        item.quoteNumber ||
                        item.QuoteNumber ||
                        item.UniqueNumber ||
                        '';

                    const rfqUrl =
                        item.rfqUrl ||
                        item.RfqUrl ||
                        item.originalRfqUrl ||
                        item.OriginalRfqUrl ||
                        '';

                    return `
                   <div class="notification-item ${isRead ? 'read' : 'unread'} query-notification"
     data-notification-id="${notificationId}"
     data-query-notification="true"
     data-response-id="${responseId}"
     data-rfq-url="${escAttr(rfqUrl)}">

                        <button type="button"
                                class="remove-notification"
                                data-notification-id="${notificationId}"
                                title="Remove from this view">
                            &times;
                        </button>

                        <div class="notification-item-title">
                            ${esc(title)}
                        </div>

                        <div class="notification-item-message">
                            ${esc(insurer)}
                        </div>

                        <div class="notification-item-message">
                            Product: ${esc(product)}
                        </div>

                        <div class="query-rfq-number">
                            RFQ Number: ${esc(rfqNumber || 'Not available')}
                        </div>

                        <button type="button"
                                class="small-btn open-query-management"
                                data-response-id="${responseId}">
                            Open Query Page
                        </button>

                    </div>
                `;
                }

                // ==========================================
                // EXISTING NORMAL NOTIFICATION LOGIC
                // KEEPING IT UNCHANGED
                // ==========================================

                const isIarResponse =
                    !isQueryNotification &&
                    responseId > 0 &&
                    message.toLowerCase().includes('iar');

                const quoteId = Number(item.quoteId || item.QuoteId || 0);

                const quotationId = Number(
                    item.quotationId || item.QuotationId || 0
                );

                const rfqMatch = message.match(
                    /RFQ\s*Number\s*:\s*([^\s]+)/i
                );

                const rfqNumber = rfqMatch
                    ? rfqMatch[1].trim()
                    : "View Comparison";

                console.log("Notification RFQ Number:", rfqNumber);
                console.log("Notification Message:", message);

                const comparisonUrl =
                    quoteId > 0 && quotationId > 0
                        ? `/IAR/AddToCompare.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}`
                        : "";

                return `
                <div class="notification-item ${isRead ? 'read' : 'unread'}"
                     data-notification-id="${notificationId}">

                    <button type="button"
                            class="remove-notification"
                            data-notification-id="${notificationId}"
                            title="Remove from this view">
                        &times;
                    </button>

                    <div class="notification-item-title">
                        ${esc(title)}
                    </div>

                    <div class="notification-item-message">
                        ${esc(message)}
                    </div>

                    ${isIarResponse && comparisonUrl ? `
                        <div style="margin-top:8px;">
                            <a href="${comparisonUrl}"
                               class="rfq-comparison-link"
                               style="color:#2563eb;font-weight:600;text-decoration:underline;">
                                RFQ Number: ${esc(rfqNumber)}
                            </a>
                        </div>
                    ` : ''}

                    ${isIarResponse ? `
                        <button type="button"
                                class="small-btn download-iar-response"
                                data-response-id="${responseId}"
                                data-notification-id="${notificationId}">
                            Download Consolidated Excel
                        </button>
                    ` : ''}

                </div>
            `;

            }).join('');

        }
        catch (error) {

            console.error('Notification Error:', error);

            notificationList.innerHTML =
                '<div class="notification-empty">Unable to load notifications.</div>';
        }
    }

//     async function loadNotifications() { zh

//         const notificationList = $('notificationList');
//         const notificationCount = $('notificationCount');

//         if (!notificationList || !notificationCount) {
//             return;
//         }

//         try {

//             notificationList.textContent = 'Loading notifications...';

//             const response = await fetch('/api/portal/notifications', {
//                 method: 'GET',
//                 headers: getAuthHeaders(),
//                 cache: 'no-store'
//             });

//             const result = await response.json();

//             if (!response.ok || result.success === false) {
//                 throw new Error(result.message || 'Unable to load notifications.');
//             }

//             // const notifications = Array.isArray(result.data)
//             //     ? result.data
//             //     : [];

//             const notifications = Array.isArray(result.data)
//                 ? result.data.filter(x => !(x.isRead ?? x.IsRead ?? false))
//                 : [];

//             const unreadCount = notifications.length;

//             // const notifications = Array.isArray(result.data)
//             //     ? result.data.filter(x => !(x.isRead ?? x.IsRead ?? false))
//             //     : [];

//             // const unreadCount = notifications.filter(
//             //     x => !(x.isRead ?? x.IsRead ?? false)
//             // ).length;

//             // notificationCount.textContent = unreadCount;
//             notificationCount.textContent =
//                 unreadCount > 99 ? '99+' : unreadCount;

//             notificationCount.style.display =
//                 unreadCount > 0 ? 'flex' : 'none';
//             // notificationCount.style.display =
//             //     unreadCount > 0 ? 'inline-block' : 'none';

//             if (notifications.length === 0) {

//                 notificationList.innerHTML =
//                     '<div class="notification-empty">No notifications available.</div>';

//                 return;
//             }


//             notificationList.innerHTML = notifications.map(item => {

//                 const responseId = Number(item.responseId || item.ResponseId || 0);
//                 const notificationId = Number(
//                     item.notificationId || item.NotificationId || 0
//                 );

//                 const title =
//                     item.notificationTitle || item.NotificationTitle || 'Notification';

//                 const message =
//                     item.notificationMessage || item.NotificationMessage || '';

//                 const isRead = item.isRead ?? item.IsRead ?? false;

//                 const isQueryNotification =
//                     /query/i.test(`${title} ${message}`);

//                 // Query notifications are handled separately from IAR response/Excel notifications.
//                 const isIarResponse =
//                     !isQueryNotification && responseId > 0 && message.toLowerCase().includes('iar');


//                 const quoteId = Number(item.quoteId || item.QuoteId || 0);
//                 const quotationId = Number(item.quotationId || item.QuotationId || 0);

//                 // const rfqMatch = message.match(
//                 //     /RFQ\s*(?:Number|No\.?)\s*:\s*([A-Za-z0-9\-\/]+)/i
//                 // );

//                 // const rfqNumber = rfqMatch ? rfqMatch[1] : "View Comparison";

//                 const rfqMatch = message.match(
//                     /RFQ\s*Number\s*:\s*([^\s]+)/i
//                 );

//                 const rfqNumber = rfqMatch
//                     ? rfqMatch[1].trim()
//                     : "View Comparison";

//                 console.log("Notification RFQ Number:", rfqNumber);
//                 console.log("Notification Message:", message);

//                 const comparisonUrl =
//                     quoteId > 0 && quotationId > 0
//                         ? `/IAR/AddToCompare.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}`
//                         : "";

//                 const queryRfqUrl =
//                     item.rfqUrl || item.RfqUrl ||
//                     item.originalRfqUrl || item.OriginalRfqUrl ||
//                     item.rfqLink || item.RfqLink || '';

//                 return `
//         <div class="notification-item ${isRead ? 'read' : 'unread'}"
//              data-notification-id="${notificationId}"
//              ${isQueryNotification ? `data-query-notification="true"
//                  data-response-id="${responseId}"
//                  data-rfq-url="${escAttr(queryRfqUrl)}"` : ''}>

// <button type="button"
//     class="remove-notification"
//     data-notification-id="${notificationId}"
//     title="Remove from this view">
//     &times;
// </button>

//             <div class="notification-item-title">
//                 ${esc(title)}
//             </div>

//             <div class="notification-item-message">
//     ${esc(message)}
// </div>

// ${isIarResponse && comparisonUrl ? `
//     <div style="margin-top:8px;">
//         <a href="${comparisonUrl}"
//            class="rfq-comparison-link"
//            style="color:#2563eb;font-weight:600;text-decoration:underline;">
//             RFQ Number: ${esc(rfqNumber)}
//         </a>
//     </div>
// ` : ''}

//             ${isIarResponse ? `
//               <button type="button"
//     class="small-btn download-iar-response"
//     data-response-id="${responseId}"
//     data-notification-id="${notificationId}">
//     Download Consolidated Excel
// </button>
//             ` : ''}

//         </div>
//     `;

//             }).join('');


//     //         notificationList.innerHTML = notifications.map(item => {

//     //             const responseId = Number(item.responseId || item.ResponseId || 0);
//     //             const notificationId = Number(
//     //                 item.notificationId || item.NotificationId || 0
//     //             );

//     //             const isIarResponse =
//     //                 responseId > 0 &&
//     //                 (item.notificationMessage || item.NotificationMessage || '')
//     //                     .toLowerCase()
//     //                     .includes('iar');

//     //             const title =
//     //                 item.notificationTitle || item.NotificationTitle || 'Notification';

//     //             const message =
//     //                 item.notificationMessage || item.NotificationMessage || '';

//     //             const isRead = item.isRead ?? item.IsRead ?? false;

//     //             return `
//     //     <div class="notification-item ${isRead ? '' : 'unread'}"
//     //          data-notification-id="${notificationId}">

//     //         <div class="notification-item-title">
//     //             ${esc(title)}
//     //         </div>

//     //         <div class="notification-item-message">
//     //             ${esc(message)}
//     //         </div>

//     //         ${isIarResponse ? `
//     //             <button type="button"
//     //                 class="small-btn download-iar-response"
//     //                 data-response-id="${responseId}"
//     //                 data-notification-id="${notificationId}">
//     //                 Download Consolidated Excel
//     //             </button>
//     //         ` : ''}

//     //     </div>
//     // `;

//     //         }).join('');

//         }
//         catch (error) {

//             console.error('Notification Error:', error);

//             notificationList.innerHTML =
//                 '<div class="notification-empty">Unable to load notifications.</div>';
//         }
//     }

    // $('notificationList')?.addEventListener('click', function (event) {

    //     const button = event.target.closest('.download-iar-response');

    //     if (!button) return;

    //     const responseId = Number(button.dataset.responseId);

    //     if (responseId > 0) {
    //         downloadIarConsolidatedExcel(responseId);
    //     }

    // });




    $('notificationList')?.addEventListener('click', async function (event) {


        const queryButton = event.target.closest('.open-query-management');

        if (queryButton) {

            event.preventDefault();
            event.stopPropagation();

            const responseId = Number(
                queryButton.dataset.responseId || 0
            );

            // Get notification ID from parent notification item
            const notificationItem =
                queryButton.closest('.notification-item');

            const notificationId = Number(
                notificationItem?.dataset.notificationId || 0
            );

            if (responseId > 0) {

                try {

                    // Mark query notification as read first
                    if (notificationId > 0) {
                        await markNotificationAsRead(notificationId);
                    }

                    // Open Query Management in the same tab
                    window.location.href =
                        `/QueryManagement.html?responseId=${encodeURIComponent(responseId)}`;

                } catch (error) {

                    console.error('Query notification read error:', error);
                }

            } else {
                alert('Response ID is missing.');
            }

            return;
        }


        // X BUTTON - REMOVE FROM UI ONLY
        const removeButton = event.target.closest('.remove-notification');

        if (removeButton) {

            event.preventDefault();
            event.stopPropagation();

            const notificationItem =
                removeButton.closest('.notification-item');

            if (notificationItem) {
                notificationItem.remove();
            }

            // Update unread count
            const remainingUnread = document.querySelectorAll(
                '#notificationList .notification-item.unread'
            ).length;

            const count = $('notificationCount');

            if (count) {
                // count.textContent = remainingUnread;
                // count.style.display =
                //     remainingUnread > 0 ? 'inline-block' : 'none';
                count.textContent =
                    remainingUnread > 99 ? '99+' : remainingUnread;

                count.style.display =
                    remainingUnread > 0 ? 'flex' : 'none';
            }

            // Empty notification message
            if (!$('notificationList').querySelector('.notification-item')) {
                $('notificationList').innerHTML =
                    '<div class="notification-empty">No notifications available.</div>';
            }

            console.log('Notification removed from UI only.');

            return;
        }

        // QUERY NOTIFICATION - open conversation; never download Excel for query alerts.
        const queryNotification = event.target.closest('.notification-item[data-query-notification="true"]');
        if (queryNotification && !event.target.closest('.remove-notification')) {
            event.preventDefault();
            const responseId = Number(queryNotification.dataset.responseId || 0);
            const rfqUrl = queryNotification.dataset.rfqUrl || '';
            const notificationId = Number(queryNotification.dataset.notificationId || 0);

            if (notificationId > 0) {
                await markNotificationAsRead(notificationId);
            }
            await openRfqQueryConversation(responseId, rfqUrl);
            return;
        }

        // DOWNLOAD EXCEL
        const downloadButton =
            event.target.closest('.download-iar-response');

        if (downloadButton) {

            const responseId =
                Number(downloadButton.dataset.responseId);

            const notificationId =
                Number(downloadButton.dataset.notificationId);

            if (responseId > 0) {

                const downloaded =
                    await downloadIarConsolidatedExcel(responseId);

                if (downloaded && notificationId > 0) {
                    await markNotificationAsRead(notificationId);
                }
            }

            return;
        }

        // NORMAL NOTIFICATION CLICK
        const notificationItem =
            event.target.closest('.notification-item');

        if (!notificationItem) return;

        const notificationId =
            Number(notificationItem.dataset.notificationId);

        if (notificationId > 0) {
            await markNotificationAsRead(notificationId);
        }

    });




    // =========================================================
    // COMMON RFQ QUERY CONVERSATION (ARRON PORTAL)
    // Query notifications do not show or trigger Excel download.
    // =========================================================

    function ensureRfqQueryModal() {
        let modal = $('rfqQueryModal');
        if (modal) return modal;

        modal = document.createElement('div');
        modal.id = 'rfqQueryModal';
        modal.style.cssText = 'display:none;position:fixed;inset:0;z-index:100000;background:rgba(15,23,42,.6);padding:18px;align-items:center;justify-content:center;';
        modal.innerHTML = `
            <div style="background:#fff;width:min(700px,100%);max-height:90vh;overflow:auto;border-radius:12px;padding:20px;box-shadow:0 18px 50px rgba(0,0,0,.25);">
                <div style="display:flex;justify-content:space-between;align-items:center;border-bottom:1px solid #e5e7eb;padding-bottom:12px;">
                    <h3 style="margin:0;color:#172554;">RFQ Query Conversation</h3>
                    <button type="button" id="rfqQueryClose" aria-label="Close" style="border:0;background:none;font-size:26px;cursor:pointer;">&times;</button>
                </div>
                <div id="rfqQueryOriginalLink" style="margin:14px 0;"></div>
                <div id="rfqQueryMessages" style="margin:12px 0;">Loading conversation...</div>
                <label for="rfqQueryReplyText" style="display:block;font-weight:600;margin:12px 0 6px;">Your Response</label>
                <textarea id="rfqQueryReplyText" rows="4" style="box-sizing:border-box;width:100%;padding:10px;border:1px solid #cbd5e1;border-radius:7px;" placeholder="Type your response..."></textarea>
                <div id="rfqQueryError" style="color:#b91c1c;margin:8px 0;" role="alert"></div>
                <button type="button" id="rfqQuerySendReply" class="small-btn">Send Response</button>
            </div>`;
        document.body.appendChild(modal);

        $('rfqQueryClose').addEventListener('click', closeRfqQueryModal);
        modal.addEventListener('click', event => {
            if (event.target === modal) closeRfqQueryModal();
        });
        $('rfqQuerySendReply').addEventListener('click', sendRfqQueryReply);
        return modal;
    }

    let activeRfqQueryId = null;
    let activeRfqQueryResponseId = null;

    function closeRfqQueryModal() {
        const modal = $('rfqQueryModal');
        if (modal) modal.style.display = 'none';
        activeRfqQueryId = null;
        activeRfqQueryResponseId = null;
    }

    function safeRfqHref(value) {
        if (!value) return '';
        try {
            const url = new URL(value, window.location.origin);
            if (url.protocol !== 'http:' && url.protocol !== 'https:') return '';
            return url.href;
        } catch {
            return '';
        }
    }

    async function openRfqQueryConversation(responseId, rfqUrl) {
        if (!responseId || responseId <= 0) {
            alert('ResponseId is missing in this query notification.');
            return;
        }

        activeRfqQueryResponseId = responseId;
        activeRfqQueryId = null;

        const modal = ensureRfqQueryModal();
        const rfqLink = safeRfqHref(rfqUrl);
        // $('rfqQueryOriginalLink').innerHTML = rfqLink
        //     ? `<a href="${escAttr(rfqLink)}" target="_blank" rel="noopener noreferrer" style="color:#2563eb;font-weight:600;text-decoration:underline;">View Original RFQ</a>`
        //     : '<span style="color:#b45309;">Original RFQ link was not supplied by the notification API.</span>';
        $('rfqQueryMessages').textContent = 'Loading conversation...';
        $('rfqQueryReplyText').value = '';
        $('rfqQueryError').textContent = '';
        modal.style.display = 'flex';

        try {
            const response = await fetch(
                `/api/insurance-company-queries/responses/${encodeURIComponent(responseId)}`,
                { method: 'GET', headers: getAuthHeaders({ 'X-Login-Id': String(state.userId) }), cache: 'no-store' }
            );
            const result = await response.json();
            if (!response.ok || result.success === false) {
                throw new Error(result.message || 'Unable to load query conversation.');
            }

            const data = result.data ?? result;
            const queries = Array.isArray(data) ? data : (data.queries || data.items || []);
            if (!queries.length) {
                $('rfqQueryMessages').innerHTML = '<div class="notification-empty">No query conversation found.</div>';
                return;
            }

            $('rfqQueryMessages').innerHTML = queries.map(query => {
                const queryId = query.queryId ?? query.QueryId ?? query.id ?? query.Id;
                const subject = query.subject ?? query.Subject ?? 'Query';
                const messages = query.messages ?? query.Messages ?? [];
                return `
                    <section style="border:1px solid #e2e8f0;border-radius:8px;padding:12px;margin:10px 0;">
                        <div style="font-weight:700;color:#1e3a8a;margin-bottom:8px;">${esc(subject)}</div>
                        ${messages.map(message => `
                            <div style="background:#f8fafc;border-radius:7px;padding:10px;margin:7px 0;">
                                <div style="font-size:12px;color:#64748b;margin-bottom:5px;">
                                    ${esc(message.senderName ?? message.senderLoginId ?? message.SenderLoginId ?? 'User')}
                                    ${esc(message.createdOn ?? message.CreatedOn ?? '')}
                                </div>
                                <div>${esc(message.message ?? message.Message ?? '')}</div>
                            </div>
                        `).join('')}
                        <button type="button" class="small-btn" data-arron-query-select="${escAttr(queryId)}">Reply to this query</button>
                    </section>`;
            }).join('');

            $('rfqQueryMessages').querySelectorAll('[data-arron-query-select]').forEach(button => {
                button.addEventListener('click', () => {
                    activeRfqQueryId = button.dataset.arronQuerySelect;
                    $('rfqQueryReplyText').focus();
                });
            });

            if (queries.length === 1) {
                const q = queries[0];
                activeRfqQueryId = q.queryId ?? q.QueryId ?? q.id ?? q.Id ?? null;
            }
        } catch (error) {
            console.error('Load RFQ query conversation failed:', error);
            $('rfqQueryMessages').textContent = '';
            $('rfqQueryError').textContent = error.message || 'Unable to load query conversation.';
        }
    }

    async function sendRfqQueryReply() {
        const message = $('rfqQueryReplyText')?.value.trim();
        const errorBox = $('rfqQueryError');
        const button = $('rfqQuerySendReply');
        if (!activeRfqQueryId) {
            errorBox.textContent = 'Please select a query conversation before replying.';
            return;
        }
        if (!message) {
            errorBox.textContent = 'Please type your response.';
            return;
        }

        try {
            button.disabled = true;
            errorBox.textContent = '';
            const response = await fetch(
                `/api/insurance-company-queries/${encodeURIComponent(activeRfqQueryId)}/messages`,
                {
                    method: 'POST',
                    headers: getAuthHeaders({
                        'Content-Type': 'application/json',
                        'X-Login-Id': String(state.userId)
                    }),
                    body: JSON.stringify({ message })
                }
            );
            const result = response.status === 204 ? null : await response.json();
            if (!response.ok || result?.success === false) {
                throw new Error(result?.message || 'Unable to send response.');
            }

            $('rfqQueryReplyText').value = '';
            await openRfqQueryConversation(activeRfqQueryResponseId,
                $('rfqQueryOriginalLink')?.querySelector('a')?.href || '');
        } catch (error) {
            console.error('Send RFQ query reply failed:', error);
            errorBox.textContent = error.message || 'Unable to send response.';
        } finally {
            button.disabled = false;
        }
    }

    async function downloadIarConsolidatedExcel(responseId) {

        try {

            const response = await fetch(
                `/api/insurance-company-rfq/notifications/${responseId}/download`,
                {
                    method: 'GET',
                    headers: getAuthHeaders({
                        'X-Login-Id': String(state.userId)
                    })
                }
            );

            if (!response.ok) {
                throw new Error('Unable to download consolidated Excel.');
            }

            const blob = await response.blob();

            const url = window.URL.createObjectURL(blob);
            const link = document.createElement('a');

            link.href = url;
            link.download = `IAR_Consolidated_Response_${responseId}.xlsx`;

            document.body.appendChild(link);
            link.click();
            link.remove();

            window.URL.revokeObjectURL(url);
            return true;
        }
        catch (error) {
            console.error(error);
            alert(error.message);
            return false;
        }
    }


    async function markNotificationAsRead(notificationId) {
        try {
            const response = await fetch(
                `/api/portal/notifications/${notificationId}/read`,
                {
                    method: 'PUT',
                    headers: getAuthHeaders()
                }
            );

            // Handle APIs that return 204 No Content
            let result = null;

            if (response.status !== 204) {
                result = await response.json();
            }

            if (!response.ok || result?.success === false) {
                throw new Error(
                    result?.message || 'Unable to mark notification as read.'
                );
            }

            await loadNotifications();
            return true;

        } catch (error) {
            console.error('Mark notification as read error:', error);
            alert(error.message);
            return false;
        }
    }

    async function markNotificationAsReadold(notificationId) {

        try {

            const response = await fetch(
                `/api/portal/notifications/${notificationId}/read`,
                {
                    method: 'PUT',
                    headers: getAuthHeaders()
                }
            );

            const result = await response.json();

            if (!response.ok || result.success === false) {
                throw new Error(
                    result.message || 'Unable to mark notification as read.'
                );
            }

            // Reload notification list.
            // Read notification remains visible with X button.
            await loadNotifications();

        }
        catch (error) {
            console.error('Mark notification as read error:', error);
            alert(error.message);
        }
    }



    /* =========================================================
       PAGE INITIALIZATION
    ========================================================= */

    if ($('year')) {
        $('year').textContent = new Date().getFullYear();
    }

    if ($('logoutBtn')) {
        $('logoutBtn').addEventListener('click', function () {

            sessionStorage.clear();

            window.location.replace('/AdminLogin.html');
        });
    }

    if (!state.userId) {

        window.location.replace('/AdminLogin.html');

        return;
    }

    autoLogoutOnTokenExpiry();

    /*
        IMPORTANT:
        Load menu separately from dashboard.
    */

    loadMenu();

    loadDashboard();

    // Load notifications when dashboard opens
    loadNotifications();


    // Notification Bell Click
    const notificationBtn = $('notificationBtn');
    const notificationDropdown = $('notificationDropdown');

    if (notificationBtn && notificationDropdown) {

        notificationBtn.addEventListener('click', function (event) {

            event.stopPropagation();

            const isHidden =
                notificationDropdown.style.display === 'none' ||
                notificationDropdown.style.display === '';

            notificationDropdown.style.display =
                isHidden ? 'block' : 'none';

            if (isHidden) {
                loadNotifications();
            }
        });

        // Close dropdown when clicking outside
        document.addEventListener('click', function (event) {

            if (!event.target.closest('.notification-wrapper')) {
                notificationDropdown.style.display = 'none';
            }

        });
    }


    /* =========================================================
       LOAD MENU
    ========================================================= */

    async function loadMenu() {

        const menuContainer = $('dynamicMenu');

        if (!menuContainer) {

            console.error(
                'dynamicMenu element not found in Default.html'
            );

            return;
        }

        try {

            const url =
                `/api/menu?userId=${encodeURIComponent(state.userId)}` +
                `&loginType=${encodeURIComponent(state.loginType)}` +
                `&locationId=${encodeURIComponent(state.locationId)}`;

            console.log('Loading menu:', url);

            // const response = await fetch(url, {
            //     cache: 'no-store'
            // });

            const response = await fetch(url, {
                cache: 'no-store',
                headers: getAuthHeaders()
            });


            const result = await response.json();

            console.log('MENU API RESPONSE:', result);

            if (!response.ok) {

                throw new Error(
                    result.message || 'Unable to load menu.'
                );
            }

            if (result.success === false) {

                throw new Error(
                    result.message || 'Unable to load menu.'
                );
            }

            /*
                API response format:

                {
                    success: true,
                    data: [...]
                }
            */

            const menuData =
                Array.isArray(result.data)
                    ? result.data
                    : [];

            renderMenu(menuData);

        }
        catch (error) {

            console.error('Menu loading error:', error);

            menuContainer.innerHTML = '';

            const home = document.createElement('a');

            home.href = '/Default.html';

            home.className = 'menu-item active';

            home.textContent = 'Home';

            menuContainer.appendChild(home);
        }
    }


    /* =========================================================
       RENDER MAIN MENU
    ========================================================= */

    function renderMenu(items) {

        const container = $('dynamicMenu');

        if (!container) {

            console.error(
                'dynamicMenu element not found.'
            );

            return;
        }

        /*
            IMPORTANT:
            Do NOT filter View Quotation.
            Do NOT filter Default.aspx.
            Do NOT remove duplicate URLs.
        */

        container.innerHTML = '';

        /*
            HOME
        */

        const home = document.createElement('a');

        home.href = '/Default.html';

        home.className = 'menu-item active';

        home.textContent = 'Home';

        container.appendChild(home);


        /*
            OTHER MENU ITEMS
        */

        if (!Array.isArray(items)) {
            return;
        }

        items.forEach(function (item) {

            if (!item) {
                return;
            }

            const menuElement =
                createMenuElement(item);

            if (menuElement) {

                container.appendChild(menuElement);
            }
        });
    }


    /* =========================================================
       CREATE MENU ELEMENT
    ========================================================= */

    function createMenuElement(item) {

        const pageName =
            getProperty(
                item,
                'pageName',
                'Page_Name'
            );

        const pageUrl =
            getProperty(
                item,
                'pageUrl',
                'Page_URL'
            );

        const children =
            getProperty(
                item,
                'children',
                'Children'
            );


        /*
            Ignore only completely invalid records.
        */

        if (!pageName) {

            return null;
        }


        const hasChildren =
            Array.isArray(children) &&
            children.length > 0;


        /*
            MENU WITH CHILDREN
        */

        if (hasChildren) {

            const wrapper =
                document.createElement('div');

            wrapper.className =
                'menu-dropdown';


            const mainLink =
                document.createElement('a');

            mainLink.className =
                'menu-item';

            mainLink.href =
                buildUrl(pageUrl);

            mainLink.textContent =
                pageName;


            /*
                If this menu has children,
                don't navigate immediately.
            */

            if (hasChildren) {

                mainLink.href = '#';

                mainLink.addEventListener(
                    'click',
                    function (event) {

                        event.preventDefault();
                    }
                );
            }


            wrapper.appendChild(mainLink);


            /*
                CHILDREN
            */

            const submenu =
                document.createElement('div');

            submenu.className =
                'submenu';


            children.forEach(function (child) {

                const childElement =
                    createChildMenuElement(child);

                if (childElement) {

                    submenu.appendChild(
                        childElement
                    );
                }
            });


            wrapper.appendChild(submenu);

            return wrapper;
        }


        /*
            SIMPLE MENU ITEM
        */

        const link =
            document.createElement('a');

        link.className =
            'menu-item';

        link.textContent =
            pageName;

        link.href =
            buildUrl(pageUrl);


        return link;
    }


    /* =========================================================
       CREATE CHILD MENU
    ========================================================= */

    function createChildMenuElement(item) {

        const pageName =
            getProperty(
                item,
                'pageName',
                'Page_Name'
            );

        const pageUrl =
            getProperty(
                item,
                'pageUrl',
                'Page_URL'
            );

        const children =
            getProperty(
                item,
                'children',
                'Children'
            );


        if (!pageName) {

            return null;
        }


        const hasChildren =
            Array.isArray(children) &&
            children.length > 0;


        /*
            CHILD WITH MORE CHILDREN
        */

        if (hasChildren) {

            const wrapper =
                document.createElement('div');

            wrapper.className =
                'submenu-item';


            const link =
                document.createElement('a');

            link.href =
                buildUrl(pageUrl);

            link.textContent =
                pageName;


            wrapper.appendChild(link);


            const nested =
                document.createElement('div');

            nested.className =
                'nested-submenu';


            children.forEach(function (child) {

                const childElement =
                    createChildMenuElement(child);

                if (childElement) {

                    nested.appendChild(
                        childElement
                    );
                }
            });


            wrapper.appendChild(nested);

            return wrapper;
        }


        /*
            NORMAL CHILD
        */

        const link =
            document.createElement('a');

        link.href =
            buildUrl(pageUrl);

        link.textContent =
            pageName;


        return link;
    }

    function buildUrl(url) {
        if (!url) return '#';

        url = String(url).trim();

        // Already absolute URL
        if (/^https?:\/\//i.test(url)) {
            return url;
        }

        // Remove ~/ and normalize
        url = url.replace(/^~\//, '/');
        url = url.replace(/^~+/, '');

        // Always make application URLs root-relative
        if (!url.startsWith('/')) {
            url = '/' + url;
        }

        return url;
    }

    /* =========================================================
       BUILD URL
    ========================================================= */

    // function buildUrl(url) { hz

    //     if (!url) {

    //         return '#';
    //     }


    //     url =
    //         String(url)
    //             .replace(/^~\//, '/')
    //             .replace(/^~/, '/');


    //     /*
    //         Existing WebForms URL
    //         e.g.

    //         Default.aspx
    //         Fire Risk Quote/NonIndustrial_Fire_PremiumCalc.aspx
    //     */

    //     if (
    //         url.toLowerCase()
    //             .endsWith('.aspx')
    //     ) {

    //         /*
    //             IMPORTANT:

    //             During migration, these are
    //             legacy WebForms pages.

    //             Keep the URL as returned by DB.
    //         */

    //         if (!url.startsWith('/')) {

    //             return '/' + url;
    //         }
    //     }


    //     return url;
    // }


    /* =========================================================
       PROPERTY HELPER
    ========================================================= */

    function getProperty(
        object,
        camelName,
        pascalName
    ) {

        if (!object) {

            return undefined;
        }


        if (
            object[camelName] !== undefined
        ) {

            return object[camelName];
        }


        if (
            object[pascalName] !== undefined
        ) {

            return object[pascalName];
        }


        return undefined;
    }


    /* =========================================================
       LOAD DASHBOARD
    ========================================================= */

    async function loadDashboard() {

        try {

            const url =
                `/api/dashboard?userId=${encodeURIComponent(state.userId)}` +
                `&loginType=${encodeURIComponent(state.loginType)}` +
                `&locationId=${encodeURIComponent(state.locationId)}`;


            console.log(
                'Loading dashboard:',
                url
            );


            // const response =
            //     await fetch(url, {
            //         cache: 'no-store'
            //     });

            const response =
                await fetch(url, {
                    cache: 'no-store',
                    headers: getAuthHeaders()
                });
            const data =
                await response.json();


            console.log(
                'DASHBOARD API RESPONSE:',
                data
            );


            if (
                !response.ok ||
                data.success === false
            ) {

                throw new Error(
                    data.message ||
                    'Unable to load dashboard.'
                );
            }


            renderDashboard(data);

        }
        catch (error) {

            console.error(
                'Dashboard error:',
                error
            );

            showMessage(
                error.message,
                true
            );
        }
    }


    /* =========================================================
       RENDER DASHBOARD
    ========================================================= */

    function renderDashboard(data) {

        if ($('welcomeUser')) {

            $('welcomeUser').textContent =
                `Welcome ${data.userName || 'User'}`;
        }


        if ($('userInfo')) {

            $('userInfo').textContent =
                `User ID: ${data.userId} | Location: ${data.locationId}`;
        }


        const c =
            data.counts || {};


        if ($('countRenewal')) {

            $('countRenewal').textContent =
                c.renewal || 0;
        }


        if ($('countProspective')) {

            $('countProspective').textContent =
                c.prospective || 0;
        }


        if ($('countLost')) {

            $('countLost').textContent =
                c.lost || 0;
        }


        if ($('countMarketingRenewal')) {

            $('countMarketingRenewal').textContent =
                c.marketingRenewal || 0;
        }


        if ($('countRenewed')) {

            $('countRenewed').textContent =
                c.renewed || 0;
        }


        if ($('countFollowUp')) {

            $('countFollowUp').textContent =
                c.followUp || 0;
        }


        if ($('countNewRequest')) {

            $('countNewRequest').textContent =
                c.newMarketingRequest || 0;
        }


        /*
            VISIBILITY
        */

        const v =
            data.visibility || {};

        // // Show only Renewal and Renewed
        // setVisible('sectionRenewal', true);
        // setVisible('sectionRenewed', true);

        // // Hide all other boxes
        // setVisible('sectionProspective', false);
        // setVisible('sectionLost', false);
        // setVisible('sectionMarketingRenewal', false);
        // setVisible('sectionFollowUp', false);
        // setVisible('sectionNewRequest', false);

        setVisible(
            'sectionRenewal',
            !!v.renewal
        );


        setVisible(
            'sectionFollowUp',
            !!v.followUp
        );


        setVisible(
            'sectionRenewed',
            !!v.renewed
        );


        setVisible(
            'sectionMarketingRenewal',
            !!v.marketing
        );


        setVisible(
            'sectionProspective',
            !!v.renewal
        );


        setVisible(
            'sectionLost',
            !!v.renewal
        );


        setVisible(
            'sectionNewRequest',
            true
        );


        /*
            DATA
        */

        fillFollowUps(
            data.marketingReminders || []
        );


        fillNewRequests(
            data.newMarketingRequests || []
        );


        fillRenewals(
            data.renewalPolicies || []
        );


        fillProspective(
            data.prospectiveClients || []
        );


        fillLost(
            data.lostPolicies || []
        );


        fillMarketingRenewals(
            data.marketingRenewals || []
        );


        fillRenewed(
            data.renewedPolicies || []
        );


        fillClients(
            data.clients || []
        );
    }


    /* =========================================================
       FOLLOW UP
    ========================================================= */

    function fillFollowUps(items) {

        const body =
            $('followUpBody');

        if (!body) return;


        body.innerHTML =
            items.length
                ? items.map(x =>
                    `<tr>
                        <td>${esc(x.clientName)}</td>
                        <td>${esc(x.tentativeDate)}</td>
                        <td>${money(x.tentativePremium)}</td>
                        <td>${esc(x.nextFollowDate)}</td>
                        <td>${esc(x.userName)}</td>
                    </tr>`
                ).join('')
                : emptyRow(5);
    }


    /* =========================================================
       NEW REQUEST
    ========================================================= */

    function fillNewRequests(items) {

        const body =
            $('newRequestBody');

        if (!body) return;


        window._newRequests =
            items;


        body.innerHTML =
            items.length
                ? items.map((x, i) => {

                    const docs =
                        (x.policyCopies || [])
                            .map(p =>
                                `<a
                                    target="_blank"
                                    rel="noopener"
                                    href="${escAttr(p)}">
                                    View
                                </a>`
                            )
                            .join(' ');


                    return `
                        <tr>

                            <td>
                                ${esc(x.callDate)}
                            </td>

                            <td>
                                ${esc(x.clientName)}
                            </td>

                            <td>
                                ${esc(x.clientGroupName)}
                            </td>

                            <td>
                                ${esc(x.policyType)}
                            </td>

                            <td>
                                ${esc(x.assignedTo)}
                            </td>

                            <td>
                                ${esc(x.status)}
                            </td>

                            <td>
                                ${docs || '-'}
                            </td>

                            <td>

                                <button
                                    class="small-btn"
                                    onclick="window.createQuote(${i})">

                                    Create Quote

                                </button>

                            </td>

                        </tr>
                    `;

                }).join('')
                : emptyRow(8);
    }


    /* =========================================================
       CREATE QUOTE
    ========================================================= */

    window.createQuote =
        async function (index) {

            const x =
                (window._newRequests || [])[index];


            if (!x) {

                return;
            }


            if (
                !confirm(
                    `Create quote for ${x.clientName || 'this client'}?`
                )
            ) {

                return;
            }


            try {

                const response =
                    await fetch(
                        '/api/dashboard/create-quote',
                        {
                            method: 'POST',

                            // headers: {
                            //     'Content-Type':
                            //         'application/json'
                            // },
                            headers: getAuthHeaders({
                                'Content-Type': 'application/json'
                            }),
                            body: JSON.stringify({

                                marketingClientId:
                                    x.clientId,

                                clientType:
                                    x.clientType || '',

                                userId:
                                    state.userId,

                                callId:
                                    x.callId,

                                policyTypeId:
                                    x.policyTypeId
                            })
                        }
                    );


                const data =
                    await response.json();


                if (
                    !response.ok ||
                    !data.success
                ) {

                    throw new Error(
                        data.message ||
                        'Unable to create quote.'
                    );
                }


                showMessage(
                    data.message ||
                    'Quote created successfully.',
                    false
                );


                if (
                    data.requestUrl
                ) {

                    window.location.href =
                        data.requestUrl;
                }

            }
            catch (e) {

                showMessage(
                    e.message,
                    true
                );
            }
        };


    /* =========================================================
       RENEWAL
    ========================================================= */

    function fillRenewals(items) {

        const body =
            $('renewalBody');

        if (!body) return;


        body.innerHTML =
            items.length
                ? items.map(x =>
                    `<tr>
                        <td>${esc(x.insuredName)}</td>
                        <td>${esc(x.product)}</td>
                        <td>${money(x.premium)}</td>
                        <td>${esc(x.policyEndDate)}</td>
                    </tr>`
                ).join('')
                : emptyRow(4);
    }


    /* =========================================================
       PROSPECTIVE
    ========================================================= */

    function fillProspective(items) {

        const body =
            $('prospectiveBody');

        if (!body) return;


        body.innerHTML =
            items.length
                ? items.map(x =>
                    `<tr>
                        <td>${esc(x.product)}</td>
                        <td>${esc(x.createdDate)}</td>
                        <td>${esc(x.insuredName)}</td>
                        <td>${money(x.totalAmount)}</td>
                        <td>${esc(x.intermediaryName)}</td>
                        <td>${esc(x.quotationId || '')}</td>
                    </tr>`
                ).join('')
                : emptyRow(6);
    }


    /* =========================================================
       LOST
    ========================================================= */

    function fillLost(items) {

        const body =
            $('lostBody');

        if (!body) return;


        body.innerHTML =
            items.length
                ? items.map(x =>
                    `<tr>
                        <td>${esc(x.insurerName)}</td>
                        <td>${esc(x.product)}</td>
                        <td>${money(x.premium)}</td>
                        <td>${esc(x.policyEndDate)}</td>
                        <td>${esc(x.created)}</td>
                    </tr>`
                ).join('')
                : emptyRow(5);
    }


    /* =========================================================
       MARKETING RENEWAL
    ========================================================= */

    function fillMarketingRenewals(items) {

        const body =
            $('marketingRenewalBody');

        if (!body) return;


        body.innerHTML =
            items.length
                ? items.map(x =>
                    `<tr>
                        <td>${esc(x.insuredName)}</td>
                        <td>${esc(x.product)}</td>
                        <td>${money(x.premium)}</td>
                        <td>${esc(x.endDate)}</td>
                        <td>${esc(x.userName)}</td>
                        <td>${esc(x.leftDays)}</td>
                    </tr>`
                ).join('')
                : emptyRow(6);
    }


    /* =========================================================
       RENEWED
    ========================================================= */

    function fillRenewed(items) {

        const body =
            $('renewedBody');

        if (!body) return;


        body.innerHTML =
            items.length
                ? items.map(x =>
                    `<tr>
                        <td>${esc(x.product)}</td>
                        <td>${esc(x.insurerName)}</td>
                        <td>${esc(x.renewDate)}</td>
                        <td>${esc(x.policyStartDate)}</td>
                        <td>${esc(x.policyEndDate)}</td>
                        <td>${money(x.premium)}</td>
                    </tr>`
                ).join('')
                : emptyRow(6);
    }


    /* =========================================================
       CLIENTS
    ========================================================= */

    function fillClients(items) {

        const body =
            $('clientList');

        if (!body) return;


        body.innerHTML =
            items.length
                ? items.map(x =>
                    `<span class="client-chip">
                        ${esc(
                        x.displayName ||
                        `${x.firstName || ''} ${x.lastName || ''}`
                    )}
                    </span>`
                ).join('')
                : '<span class="muted">No users found.</span>';
    }


    /* =========================================================
       HELPERS
    ========================================================= */

    function setVisible(id, visible) {

        const element =
            $(id);

        if (!element) {

            return;
        }


        element.style.display =
            visible ? '' : 'none';
    }


    function emptyRow(count) {

        return `
            <tr>
                <td
                    colspan="${count}"
                    class="empty">

                    No records found.

                </td>
            </tr>
        `;
    }


    function money(value) {

        const number =
            Number(value || 0);


        return number.toLocaleString(
            'en-IN',
            {
                minimumFractionDigits: 0,
                maximumFractionDigits: 2
            }
        );
    }


    function esc(value) {

        return String(
            value ?? ''
        ).replace(
            /[&<>'"]/g,
            c => ({
                '&': '&amp;',
                '<': '&lt;',
                '>': '&gt;',
                "'": '&#39;',
                '"': '&quot;'
            }[c])
        );
    }


    function escAttr(value) {

        return esc(value);
    }


    function showMessage(
        message,
        error
    ) {

        const element =
            $('pageMessage');

        if (!element) {

            console.error(message);

            return;
        }


        element.textContent =
            message;


        element.className =
            `message ${error
                ? 'error'
                : 'success'
            }`;


        setTimeout(
            () => element.classList.add('hidden'),
            5000
        );
    }

})();