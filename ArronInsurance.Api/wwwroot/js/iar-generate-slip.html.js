(function () {
    'use strict';

    const p = new URLSearchParams(location.search);
    const quoteId = Number(p.get('quoteId') || 0);
    const quotationId = Number(p.get('quotationId') || 0);
    const productId = Number(p.get('productId') || 0);

    // ASP.NET Core normally serializes C# properties as camelCase.
    // The old HTML page expected PascalCase. Keep this helper so both formats work.
    function pick(obj, ...names) {
        if (!obj || typeof obj !== 'object') return '';
        for (const name of names) {
            if (Object.prototype.hasOwnProperty.call(obj, name) && obj[name] !== null && obj[name] !== undefined) {
                return obj[name];
            }
            const key = Object.keys(obj).find(k => k.toLowerCase() === String(name).toLowerCase());
            if (key && obj[key] !== null && obj[key] !== undefined) return obj[key];
        }
        return '';
    }

    const esc = v => String(v ?? '').replace(/[&<>"']/g, x => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[x]));
    const amt = v => Number(v || 0).toLocaleString('en-IN', { maximumFractionDigits: 0 });
    const arr = v => Array.isArray(v) ? v : [];

    function toggle(id) {
        const e = document.getElementById(id);
        if (e) e.classList.toggle('collapsed');
    }
    window.toggle = toggle;

    function setLink(id, url) {
        const e = document.getElementById(id);
        if (e) e.href = url;
    }

    function render(model) {
        const uniqueNumber = pick(model, 'UniqueNumber', 'uniqueNumber');
        document.title = `IAR Generate Slip - ${uniqueNumber || quoteId}`;

        const q = (label, value, pre = false) =>
            `<div class="rfq"><b></b><strong>${esc(label)}</strong><span class="${pre ? 'pre-line' : ''}">${esc(value || '')}</span></div>`;

        const insuredName = pick(model, 'InsuredName', 'insuredName');
        const address = pick(model, 'Address', 'address');
        const occupancy = pick(model, 'Occupancy', 'occupancy');
        const policyType = pick(model, 'PolicyType', 'policyType');
        const policyPeriod = pick(model, 'PolicyPeriod', 'policyPeriod');
        const subjectMatter = pick(model, 'SubjectMatter', 'subjectMatter');
        const coverage = pick(model, 'Coverage', 'coverage');
        const sumInsured = pick(model, 'SumInsured', 'sumInsured');

        document.getElementById('rfqContent').innerHTML =
            q('Unique Number', uniqueNumber) +
            q('Name of Insured:', insuredName) +
            q('Address', address, true) +
            q('Additional Insured', 'As per policy schedule') +
            q('Occupancy', occupancy, true) +
            q('Type of Policy', policyType) +
            q('Policy Period', policyPeriod) +
            q('Subject Matter Insured', subjectMatter) +
            q('Coverage', coverage, true) +
            q('Business Interruption cover', 'FLOP & MLOP required') +
            q('Indemnity Period (Loss of Profit cover)', '12 months') +
            q('Sum Insured (Bifurcation in Annexure 1)', sumInsured);

        // -----------------------------
        // ANNEXURE A / LOCATIONS
        // -----------------------------
        const locations = arr(pick(model, 'Locations', 'locations'));
        let locationHtml = '';
        const totals = [0, 0, 0, 0, 0, 0];

        locations.forEach((x, i) => {
            const building = Number(pick(x, 'Building', 'building') || 0);
            const pnm = Number(pick(x, 'PlantAndMachinery', 'plantAndMachinery') || 0);
            const stock = Number(pick(x, 'Stock', 'stock') || 0);
            const furniture = Number(pick(x, 'Furniture', 'furniture') || 0);
            const other = Number(pick(x, 'Other', 'other') || 0);
            const total = Number(pick(x, 'Total', 'total') || (building + pnm + stock + furniture + other));

            totals[0] += building;
            totals[1] += pnm;
            totals[2] += stock;
            totals[3] += furniture;
            totals[4] += other;
            totals[5] += total;

            locationHtml += `<tr>
                <td>${esc(pick(x, 'SrNo', 'srNo') || (i + 1))}</td>
                <td class="left">${esc(pick(x, 'CompanyName', 'companyName'))}</td>
                <td>${amt(building)}</td>
                <td>${amt(pnm)}</td>
                <td>${amt(stock)}</td>
                <td>${amt(furniture)}</td>
                <td>${amt(other)}</td>
                <td><b>${amt(total)}</b></td>
            </tr>`;
        });

        document.getElementById('locationBody').innerHTML =
            locationHtml || '<tr><td colspan="8">No location details available.</td></tr>';
        document.getElementById('locationFoot').innerHTML =
            `<tr><td colspan="2">TOTAL</td><td>${amt(totals[0])}</td><td>${amt(totals[1])}</td><td>${amt(totals[2])}</td><td>${amt(totals[3])}</td><td>${amt(totals[4])}</td><td>${amt(totals[5])}</td></tr>`;

        // -----------------------------
        // CLAIM EXPERIENCE
        // -----------------------------
        const claims = arr(pick(model, 'ClaimCompanies', 'claimCompanies'));
        document.getElementById('claimsContent').innerHTML = claims.length
            ? `<div class="claim-description">Claims experience as per the saved quotation.</div>
               <div class="claim-cards">${claims.map(c => {
                    const companyName = pick(c, 'CompanyName', 'companyName');
                    const rows = arr(pick(c, 'Rows', 'rows'));
                    return `<div class="claim-card">
                        <div class="claim-card-title">${esc(companyName)}</div>
                        <table class="claim-table">
                            <thead><tr><th>Year</th><th>Premium<br>bef. GST (₹)</th><th>Incurred<br>claims (₹)</th><th>Claims<br>Ratio</th></tr></thead>
                            <tbody>${rows.map(r => {
                                const premium = Number(pick(r, 'Premium', 'premium') || 0);
                                const incurred = Number(pick(r, 'Incurred', 'incurred') || 0);
                                const ratio = Number(pick(r, 'Ratio', 'ratio') || 0);
                                const isTotal = Boolean(pick(r, 'IsTotal', 'isTotal'));
                                return `<tr class="${isTotal ? 'claim-total' : ''}"><td>${esc(pick(r, 'Year', 'year'))}</td><td>${premium.toLocaleString('en-IN', { minimumFractionDigits: 3 })}</td><td>${incurred.toLocaleString('en-IN', { minimumFractionDigits: 3 })}</td><td>${ratio.toFixed(2)}%</td></tr>`;
                            }).join('')}</tbody>
                        </table>
                    </div>`;
               }).join('')}</div>`
            : '<div>No claim experience available.</div>';

        // -----------------------------
        // ADD ON COVERS
        // -----------------------------
        const addons = arr(pick(model, 'Addons', 'addons'));
        document.getElementById('addonsBody').innerHTML = addons.length
            ? addons.map(x => `<tr><td>${esc(pick(x, 'AddonName', 'addonName', 'Name', 'name'))}</td><td>${esc(pick(x, 'AddonValue', 'addonValue', 'Value', 'value'))}</td></tr>`).join('')
            : '<tr><td colspan="2">No add-on covers selected.</td></tr>';

        // -----------------------------
        // CLAUSES
        // -----------------------------
        const clauses = arr(pick(model, 'Clauses', 'clauses'));
        document.getElementById('clausesBody').innerHTML = clauses.length
            ? clauses.map(x => {
                const name = typeof x === 'string' ? x : pick(x, 'ClauseName', 'clauseName', 'Name', 'name');
                const value = typeof x === 'string' ? 'Selected' : pick(x, 'ClauseValue', 'clauseValue', 'Value', 'value') || 'Selected';
                return `<tr><td>${esc(name)}</td><td>${esc(value)}</td></tr>`;
            }).join('')
            : '<tr><td colspan="2">No clauses selected.</td></tr>';

        const specialConditions = pick(model, 'SpecialConditions', 'specialConditions');
        const notes = pick(model, 'Notes', 'notes');
        document.getElementById('specialText').textContent = specialConditions || 'No special conditions.';
        document.getElementById('notesText').textContent = notes || 'No notes available.';

        // Always use the static HTML route after the migration.
        setLink('backLink', `/IAR/PremiumCalc.html?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`);
        setLink('excelLink', `/GenerateSlip/ExportExcel?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`);
        setLink('wordLink', `/GenerateSlip/ExportWord?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`);
        setLink('pdfLink', `/GenerateSlip/ExportPdf?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`);
        setLink('printLink', `/GenerateSlip/Index.html?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}&print=1`);

        document.getElementById('mailQuoteId').value = quoteId;
        document.getElementById('mailQuotationId').value = quotationId;
        document.getElementById('mailProductId').value = productId;
        document.getElementById('mailSubject').value = pick(model, 'MailSubject', 'mailSubject') || 'Industrial All Risk (IAR) - Quotation';
        document.getElementById('mailMessage').value = pick(model, 'MailBody', 'mailBody') || 'Dear Sir/Madam,\n\nKindly provide your quotation based on the attached IAR information.';
    }

    async function load() {
        if (!quoteId || !quotationId) {
            showMessage('quoteId and quotationId are required.', true);
            return;
        }

        try {
            const r = await fetch(`/api/generate-slip?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(productId)}`, { cache: 'no-store' });
            const d = await r.json();
            if (!r.ok) throw new Error(pick(d, 'message', 'Message') || 'Unable to load slip.');
            render(d);

            if (p.get('mailsent') === '1') {
                showMessage(`Quotation mail sent successfully to ${p.get('to') || 'the recipient'}.`, false);
            }

            if (p.get('print') === '1') {
                document.querySelectorAll('.section').forEach(x => x.classList.remove('collapsed'));
                setTimeout(() => window.print(), 400);
            }
        } catch (e) {
            showMessage(e.message || 'Unable to load Generate Slip.', true);
        }
    }

    function showMessage(message, isError) {
        const el = document.getElementById('message');
        if (!el) return;
        el.textContent = message;
        el.hidden = false;
        el.classList.toggle('error', !!isError);
        el.classList.toggle('success', !isError);
    }

    function setMailVisible(visible) {
        const popup = document.getElementById('mailPopup');
        const overlay = document.getElementById('mailOverlay');
        if (!popup || !overlay) return false;

        // Use both the hidden attribute and explicit display so the popup is
        // reliable even if another stylesheet overrides the HTML hidden rule.
        popup.hidden = !visible;
        overlay.hidden = !visible;
        popup.style.display = visible ? 'block' : 'none';
        overlay.style.display = visible ? 'block' : 'none';
        popup.setAttribute('aria-hidden', visible ? 'false' : 'true');
        overlay.setAttribute('aria-hidden', visible ? 'false' : 'true');
        document.body.classList.toggle('mail-open', visible);
        return true;
    }

    function prepareMailForm() {
        const q = Number(new URLSearchParams(location.search).get('quoteId') || quoteId || 0);
        const qo = Number(new URLSearchParams(location.search).get('quotationId') || quotationId || 0);
        const pr = Number(new URLSearchParams(location.search).get('productId') || productId || 0);
        const quoteEl = document.getElementById('mailQuoteId');
        const quotationEl = document.getElementById('mailQuotationId');
        const productEl = document.getElementById('mailProductId');
        if (quoteEl) quoteEl.value = q;
        if (quotationEl) quotationEl.value = qo;
        if (productEl) productEl.value = pr;
        return { q, qo, pr };
    }

    window.openMailPopup = function (event) {
        if (event && typeof event.preventDefault === 'function') event.preventDefault();
        prepareMailForm();
        const popup = document.getElementById('mailPopup');
        const error = document.getElementById('mailError');
        if (!popup) {
            console.error('IAR Generate Slip: #mailPopup was not found.');
            return false;
        }
        setMailVisible(true);
        if (error) error.hidden = true;
        const input = document.getElementById('mailTo');
        if (input) setTimeout(() => input.focus(), 50);
        return false;
    };

    window.closeMailPopup = function (event) {
        if (event && typeof event.preventDefault === 'function') event.preventDefault();
        setMailVisible(false);
        return false;
    };

    function validAddresses(value) {
        if (!value || !value.trim()) return false;
        const parts = value.split(/[;,]/).map(x => x.trim()).filter(Boolean);
        return parts.length > 0 && parts.every(x => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(x));
    }

    async function searchRecipients(value) {
        const box = document.getElementById('mailSuggestions');
        if (!box) return;
        if (!value || value.trim().length < 2) {
            box.innerHTML = '';
            box.hidden = true;
            return;
        }
        try {
            const r = await fetch(`/GenerateSlip/email-recipients?searchTerm=${encodeURIComponent(value.trim())}`, { cache: 'no-store' });
            if (!r.ok) return;
            const data = await r.json();
            const rows = Array.isArray(data) ? data : [];
            box.innerHTML = rows.map(x => {
                const email = pick(x, 'emailAddress', 'EmailAddress', 'email');
                const name = pick(x, 'displayName', 'DisplayName', 'name');
                const group = pick(x, 'groupName', 'GroupName');
                return `<button type="button" class="mail-suggestion" data-email="${esc(email)}"><strong>${esc(name || email)}</strong><small>${esc(email)}${group ? ` · ${esc(group)}` : ''}</small></button>`;
            }).join('');
            box.hidden = rows.length === 0;
            box.querySelectorAll('.mail-suggestion').forEach(btn => btn.addEventListener('click', () => {
                const input = document.getElementById('mailTo');
                input.value = btn.getAttribute('data-email') || '';
                box.hidden = true;
            }));
        } catch (_) { /* recipient lookup is optional */ }
    }

    function initMail() {
        // Wire by id, data-action and delegated click so the button works even
        // when the page is loaded/re-rendered after DOMContentLoaded.
        const mailButton = document.getElementById('openMailButton') || document.querySelector('[data-action="open-mail"]');
        if (mailButton && !mailButton.dataset.mailBound) {
            mailButton.dataset.mailBound = '1';
            mailButton.addEventListener('click', window.openMailPopup);
        }
        document.addEventListener('click', function (e) {
            const button = e.target && e.target.closest ? e.target.closest('#openMailButton,[data-action="open-mail"]') : null;
            if (button) window.openMailPopup(e);
        });

        const mailOverlay = document.getElementById('mailOverlay');
        if (mailOverlay) {
            mailOverlay.addEventListener('click', window.closeMailPopup);
        }

        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') window.closeMailPopup();
        });

        const form = document.getElementById('emailForm');
        const mailTo = document.getElementById('mailTo');
        const mailCc = document.getElementById('mailCc');
        const error = document.getElementById('mailError');
        const sendButton = document.getElementById('sendEmail');

        if (mailTo) {
            let timer;
            mailTo.addEventListener('input', function () {
                clearTimeout(timer);
                timer = setTimeout(() => searchRecipients(mailTo.value), 250);
            });
        }


        if (form) {
            form.addEventListener('submit', async function (e) {
                e.preventDefault();

                error.hidden = true;

                const to = mailTo.value.trim();
                const cc = mailCc.value.trim();
                const subject = document.getElementById('mailSubject').value.trim();
                const message = document.getElementById('mailMessage').value;

                if (!validAddresses(to)) {
                    error.textContent = 'Please enter a valid recipient email address.';
                    error.hidden = false;
                    mailTo.focus();
                    return;
                }

                if (cc && !validAddresses(cc)) {
                    error.textContent = 'Please enter a valid CC email address.';
                    error.hidden = false;
                    mailCc.focus();
                    return;
                }

                if (!subject) {
                    error.textContent = 'Please enter the email subject.';
                    error.hidden = false;
                    document.getElementById('mailSubject').focus();
                    return;
                }

                // Open a blank tab synchronously to avoid popup blocking.
                const outlookWindow = window.open('about:blank', '_blank');

                if (!outlookWindow) {
                    error.textContent =
                        'Please allow pop-ups for this site and try again.';
                    error.hidden = false;
                    return;
                }

                sendButton.disabled = true;
                sendButton.textContent = 'Preparing Outlook...';

                try {
                    // Download the selected files using the existing export links.
                    const downloads = [];

                    if (document.getElementById('attachExcel')?.checked) {
                        downloads.push('excelLink');
                    }

                    if (document.getElementById('attachPdf')?.checked) {
                        downloads.push('pdfLink');
                    }

                    for (const id of downloads) {
                        const link = document.getElementById(id);

                        if (!link || !link.href) {
                            throw new Error(
                                `The ${id === 'excelLink' ? 'Excel' : 'PDF'} export link is unavailable.`
                            );
                        }

                        // Open the existing export endpoint separately.
                        const downloadWindow = window.open(link.href, '_blank');

                        if (!downloadWindow) {
                            throw new Error(
                                'Allow pop-ups to download the selected attachments.'
                            );
                        }
                    }

                    const params = [
                        'to=' + encodeURIComponent(
                            to.replace(/[;,]\s*/g, ',')
                        ),
                        'subject=' + encodeURIComponent(subject),
                        'body=' + encodeURIComponent(
                            message.replace(/\r\n/g, '\n')
                                .replace(/\r/g, '\n')
                                .replace(/\n/g, '\r\n')
                        )
                    ];

                    if (cc) {
                        params.push(
                            'cc=' + encodeURIComponent(
                                cc.replace(/[;,]\s*/g, ',')
                            )
                        );
                    }

                    const outlookUrl =
                        'https://outlook.office.com/mail/deeplink/compose?' +
                        params.join('&');

                    outlookWindow.location.href = outlookUrl;

                    window.closeMailPopup();

                    showMessage(
                        'Outlook draft opened. Review the email, attach the downloaded files, and click Send.',
                        false
                    );
                } catch (ex) {
                    if (!outlookWindow.closed) {
                        outlookWindow.close();
                    }

                    error.textContent =
                        ex.message || 'Unable to open the Outlook draft.';
                    error.hidden = false;
                } finally {
                    sendButton.disabled = false;
                    sendButton.textContent = 'Send Mail';
                }
            });
        }


        // if (form) { HZ
        //     form.addEventListener('submit', async function (e) {
        //         e.preventDefault();
        //         error.hidden = true;

        //         if (!validAddresses(mailTo.value)) {
        //             error.textContent = 'Please enter a valid recipient email address.';
        //             error.hidden = false;
        //             mailTo.focus();
        //             return;
        //         }
        //         if (mailCc.value && !validAddresses(mailCc.value)) {
        //             error.textContent = 'Please enter a valid CC email address.';
        //             error.hidden = false;
        //             mailCc.focus();
        //             return;
        //         }

        //         sendButton.disabled = true;
        //         sendButton.textContent = 'Sending...';

        //         try {
        //             const payload = new URLSearchParams();
        //             payload.set('QuoteId', quoteId);
        //             payload.set('QuotationId', quotationId);
        //             payload.set('ProductId', productId);
        //             payload.set('MailTo', mailTo.value.trim());
        //             payload.set('MailCC', mailCc.value.trim());
        //             payload.set('MailSubject', document.getElementById('mailSubject').value.trim());
        //             payload.set('MailBody', document.getElementById('mailMessage').value);
        //             payload.set('AttachExcel', document.getElementById('attachExcel').checked ? 'true' : 'false');
        //             payload.set('AttachPdf', document.getElementById('attachPdf').checked ? 'true' : 'false');

        //             const r = await fetch('/GenerateSlip/SendMail', {
        //                 method: 'POST',
        //                 headers: { 'Content-Type': 'application/x-www-form-urlencoded; charset=UTF-8', 'Accept': 'application/json' },
        //                 body: payload.toString()
        //             });

        //             let result = {};
        //             try { result = await r.json(); } catch (_) { }

        //             if (!r.ok || result.success === false) {
        //                 throw new Error(result.message || 'Unable to send mail. Check SMTP configuration and recipient address.');
        //             }

        //             closeMailPopup();
        //             showMessage(result.message || 'Quotation mail sent successfully.', false);
        //         } catch (ex) {
        //             error.textContent = ex.message || 'Unable to send mail.';
        //             error.hidden = false;
        //         } finally {
        //             sendButton.disabled = false;
        //             sendButton.textContent = 'Send Mail';
        //         }
        //     });
        // }
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initMail, { once: true });
    } else {
        initMail();
    }

    load();
})();
