/* Query-only notification enhancement.
   Add this helper inside the existing Arron Portal notification script.
   Keep the existing normal notification rendering and Excel handlers unchanged. */

function isQueryNotification(item) {
    const title = item.notificationTitle || item.NotificationTitle || "";
    return item.isQueryNotification === true ||
           item.IsQueryNotification === true ||
           /query/i.test(title);
}

function buildOriginalQuoteUrl(item) {
    const product = String(item.productCode || item.ProductCode || "").toUpperCase();
    const quoteId = Number(item.quoteId || item.QuoteId || 0);
    const quotationId = Number(item.quotationId || item.QuotationId || 0);
    if (!quoteId || !quotationId) return "";

    const q = new URLSearchParams();
    // The user supplied URL patterns. Info is intentionally omitted because
    // its source/value has not been established; never fabricate it.
    switch (product) {
        case "IAR":
            return `/IAR/GenerateSlip.html?quoteId=${quoteId}&quotationId=${quotationId}&productId=0`;
        case "CGL":
            return `/CGL/generate-slip.html?quoteId=${quoteId}&quotationId=${quotationId}&slipGenerated=true`;
        case "SAT":
            return `/SAT/generate-slip.html?quoteId=${quoteId}&quotationId=${quotationId}&slipGenerated=true`;
        case "EAR":
        case "ENGINEERING":
            return `/Engineering/generate-slip.html?quoteId=${quoteId}&quotationId=${quotationId}&productId=8`;
        case "PEEI":
            return `/EEI/PEEIGenerateSlip.html?QuotationID=${quotationId}&QuoteID=${quoteId}`;
        case "ALLRISK":
        case "IAR-ALLRISK":
            return `/AllRisk/generate-slip.html?quoteId=${quoteId}&quotationId=${quotationId}`;
        case "CRIME":
            return `/Crime/Crime_GenerateSlip.html?QuotationID=${quotationId}&QuoteID=${quoteId}`;
        case "MARINE":
            return `/Marine/generate-slip.html?quotationId=${quotationId}&quoteid=${quoteId}`;
        default:
            return "";
    }
}

/* In the existing notifications.map(item => ...) template, branch only
   query notifications to this markup. Leave the existing else/template intact. */
function renderQueryNotificationold(item) {
    const responseId = Number(item.responseId || item.ResponseId || 0);
    const notificationId = Number(item.notificationId || item.NotificationId || 0);
    const title = item.notificationTitle || item.NotificationTitle || "Insurance Company Query";
    const message = item.notificationMessage || item.NotificationMessage || "";
    const insurer = item.insuranceCompanyName || item.InsuranceCompanyName || "Insurance Company";
    const quoteUrl = buildOriginalQuoteUrl(item);

    return `
      <div class="notification-item unread query-notification"
           data-notification-id="${notificationId}"
           data-query-response-id="${responseId}">
        <div class="notification-item-title">${esc(title)}</div>
        <div class="notification-item-message">${esc(insurer)} has raised/replied to a query.</div>
        <div class="notification-item-message">${esc(message)}</div>
        ${quoteUrl ? `<a class="query-original-quote-link"
             href="${quoteUrl}" target="_blank" rel="noopener">View Original Quote</a>` : ""}
        <button type="button" class="small-btn open-query-management"
                data-response-id="${responseId}">View Query</button>
      </div>`;
}




function renderQueryNotification(item) {
    const responseId = Number(item.responseId || item.ResponseId || 0);
    const notificationId = Number(item.notificationId || item.NotificationId || 0);

    const title = item.notificationTitle ||
        item.NotificationTitle || "Insurance Company Query";

    const message = item.notificationMessage ||
        item.NotificationMessage || "";

    const insurer = item.insuranceCompanyName ||
        item.InsuranceCompanyName || "Insurance Company";

    const product = item.productCode ||
        item.ProductCode || "";

    const rfqNumber = item.rfqNumber ||
        item.RFQNumber || item.quoteNumber ||
        item.QuoteNumber || "";

    const rfqUrl = item.rfqUrl ||
        item.RfqUrl || item.originalRfqUrl ||
        item.OriginalRfqUrl || "";

    return `
      <div class="notification-item unread query-notification"
           data-notification-id="${notificationId}"
           data-query-notification="true"
           data-response-id="${responseId}"
           data-rfq-url="${escAttr(rfqUrl)}">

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
            RFQ Number: ${esc(rfqNumber || "Not available")}
        </div>

        <button type="button"
                class="small-btn open-query-management"
                data-response-id="${responseId}">
            Open Query Page
        </button>

        <button type="button"
                class="remove-notification"
                data-notification-id="${notificationId}"
                title="Remove from this view">
            &times;
        </button>
      </div>`;
}


/* In the current notificationList click listener, add this branch BEFORE
   the NORMAL NOTIFICATION CLICK branch. */
async function handleQueryNotificationClick(event) {
    const button = event.target.closest(".open-query-management");
    if (!button) return false;

    event.preventDefault();
    event.stopPropagation();

    const responseId = Number(button.dataset.responseId);
    if (responseId > 0) {
        window.location.href = `/QueryManagement.html?responseId=${encodeURIComponent(responseId)}`;
    }
    return true;
}

/* Product quote navigation for QueryManagement page. */
window.QueryQuoteNavigation = { buildOriginalQuoteUrl };
