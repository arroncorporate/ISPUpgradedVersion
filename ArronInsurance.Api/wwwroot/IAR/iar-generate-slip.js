(function () {
    'use strict';

    const p = new URLSearchParams(location.search);

    const loginId = sessionStorage.getItem('loginId')
        || sessionStorage.getItem('OTPUserID')
        || '';

    function readStoredToken() {
        let token =
            localStorage.getItem('Arron-Token') ||
            sessionStorage.getItem('Arron-Token') ||
            sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken');

        if (!token) {
            for (const storage of [localStorage, sessionStorage]) {
                try {
                    const userData = JSON.parse(
                        storage.getItem('LOGINUSERDATA') || '{}'
                    );

                    token = userData.token || userData.Token ||
                        userData.accessToken || userData.AccessToken;

                    if (token) break;
                } catch (e) {
                    // Existing login data ko modify nahi karna
                }
            }
        }

        return String(token || '').replace(/^Bearer\s+/i, '').trim();
    }

    async function apiFetch(url, options = {}) {
        const token = readStoredToken();

        if (!token) {
            window.location.replace('/AdminLogin.html?reason=session-expired');
            throw new Error('Login session missing. Please login again.');
        }

        const headers = new Headers(options.headers || {});
        headers.set('Authorization', `Bearer ${token}`);
        headers.set('X-Login-Id', loginId);


        const response = await fetch(url, {
            ...options,
            headers
        });

        if (response.status === 401) {
            window.location.replace('/AdminLogin.html?reason=session-expired');
            throw new Error('Login session expired. Please login again.');
        }

        return response;
    }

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


    function bindAuthenticatedDownload(id, fallbackFileName) {
        const link = document.getElementById(id);

        if (!link || link.dataset.jwtDownloadBound === '1') return;

        link.dataset.jwtDownloadBound = '1';

        link.addEventListener('click', async function (event) {
            event.preventDefault();

            if (link.dataset.downloading === '1') return;
            link.dataset.downloading = '1';

            try {
                const response = await apiFetch(link.href, {
                    method: 'GET',
                    credentials: 'same-origin',
                    cache: 'no-store'
                });

                if (!response.ok) {
                    const details = await response.text().catch(() => '');
                    throw new Error(
                        `Download failed (${response.status}). ` +
                        details.substring(0, 200)
                    );
                }

                const blob = await response.blob();

                if (!blob.size) {
                    throw new Error('The downloaded file is empty.');
                }

                // Prefer the filename supplied by the server.
                let fileName = fallbackFileName;
                const disposition = response.headers.get('Content-Disposition');

                if (disposition) {
                    const match =
                        disposition.match(/filename\*=UTF-8''([^;]+)/i) ||
                        disposition.match(/filename="?([^";]+)"?/i);

                    if (match) {
                        try {
                            fileName = decodeURIComponent(
                                match[1].replace(/^UTF-8''/i, '')
                            );
                        } catch (_) {
                            fileName = match[1];
                        }
                    }
                }

                const objectUrl = URL.createObjectURL(blob);
                const downloadLink = document.createElement('a');

                downloadLink.href = objectUrl;
                downloadLink.download = fileName;
                document.body.appendChild(downloadLink);
                downloadLink.click();
                downloadLink.remove();

                setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);

            } catch (error) {
                console.error(`JWT download error (${id}):`, error);
                showMessage(
                    error.message || 'Unable to download the file.',
                    true
                );
            } finally {
                delete link.dataset.downloading;
            }
        });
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
        // The API repository returns only clauses whose IDs are saved on this quotation.
        // Match CGL's slip: display only the selected clause names, never a default 'Selected' value.
        const clauses = arr(pick(model, 'Clauses', 'clauses'))
            .map(x => typeof x === 'string' ? x : pick(x, 'ClauseName', 'clauseName', 'Name', 'name'))
            .map(x => String(x || '').trim())
            .filter(Boolean);
        const clausesSection = document.getElementById('clausesSection');
        const clausesBody = document.getElementById('clausesBody');
        clausesSection.hidden = clauses.length === 0;
        clausesBody.innerHTML = clauses.map(name => `<tr><td class="clause-name">${esc(name)}</td></tr>`).join('');

        // -----------------------------
        // DEDUCTIBLES
        // -----------------------------
        const deductibles = arr(pick(model, 'Deductibles', 'deductibles'))
            .map(x => ({
                name: String(pick(x, 'Deductible', 'deductible') || '').trim(),
                value: String(pick(x, 'DeductibleValue', 'deductibleValue') || '').trim()
            }))
            .filter(x => x.name || x.value);
        const deductiblesSection = document.getElementById('deductiblesSection');
        if (deductiblesSection) {
            deductiblesSection.hidden = false;
            document.getElementById('deductiblesBody').innerHTML = deductibles.length
                ? deductibles
                    .map(x => `<tr><td class="left">${esc(x.name)}</td><td class="left pre-line">${esc(x.value)}</td></tr>`)
                    .join('')
                : '<tr><td colspan="2">No deductibles saved.</td></tr>';
        }

        const specialConditions = pick(model, 'SpecialConditions', 'specialConditions');
        const notes = pick(model, 'Notes', 'notes');
        document.getElementById('specialText').textContent = specialConditions || 'No special conditions.';
        document.getElementById('notesText').textContent = notes || 'No notes available.';

        // Always use the static HTML route after the migration.
        setLink('backLink', `/IAR/PremiumCalc.html?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`);
        setLink('excelLink', `/GenerateSlip/ExportExcel?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`);
        setLink('wordLink', `/GenerateSlip/ExportWord?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`);
        setLink('pdfLink', `/GenerateSlip/ExportPdf?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`);
        setLink('printLink', `/IAR/GenerateSlip.html?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}&print=1`);


        bindAuthenticatedDownload(
            'excelLink',
            `IAR_GenerateSlip_${quoteId}.xlsx`
        );

        bindAuthenticatedDownload(
            'wordLink',
            `IAR_GenerateSlip_${quoteId}.docx`
        );

        bindAuthenticatedDownload(
            'pdfLink',
            `IAR_GenerateSlip_${quoteId}_${quotationId}.pdf`
        );


        document.getElementById('mailQuoteId').value = quoteId;
        document.getElementById('mailQuotationId').value = quotationId;
        document.getElementById('mailProductId').value = productId;
        // document.getElementById('mailSubject').value = pick(model, 'MailSubject', 'mailSubject') || 'Industrial All Risk (IAR) - Quotation';
        const baseMailSubject = String(pick(model, 'MailSubject', 'mailSubject') ||'Industrial All Risk (IAR) - Quotation').trim();
        const subjectUniqueNumber = String(uniqueNumber || '').trim();

        document.getElementById('mailSubject').value =
            subjectUniqueNumber &&
                !baseMailSubject.toLowerCase().includes(subjectUniqueNumber.toLowerCase())
                ? `${baseMailSubject} - Unique No: ${subjectUniqueNumber}`
                : baseMailSubject;


        document.getElementById('mailMessage').value = pick(model, 'MailBody', 'mailBody') || 'Dear Sir/Madam,\n\nKindly provide your quotation based on the attached IAR information.';
    }

    async function load() {
        if (!quoteId || !quotationId) {
            showMessage('quoteId and quotationId are required.', true);
            return;
        }

        try {
            const r = await apiFetch(`/api/generate-slip?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(productId)}`, { cache: 'no-store' });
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
        // popup.style.display = visible ? 'block' : 'none';
        popup.style.display = visible ? 'flex' : 'none';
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


//     async function searchRecipients(value) {
//         const box = document.getElementById('mailSuggestions');
//         if (!box) return;

//         if (!value || value.trim().length < 2) {
//             box.innerHTML = '';
//             box.hidden = true;
//             return;
//         }

//         try {
//             const response = await apiFetch(
//                 `/GenerateSlip/email-recipients?searchTerm=${encodeURIComponent(value.trim())}`,
//                 { cache: 'no-store' }
//             );

//             if (!response.ok) return;

//             const data = await response.json();
//             const rows = Array.isArray(data) ? data : [];

//             // Group contacts by groupName; individual contacts remain separate.
//             const groups = new Map();

//             rows.forEach(x => {
//                 const email = String(
//                     pick(x, 'emailAddress', 'EmailAddress', 'email') || ''
//                 ).trim();

//                 const name = String(
//                     pick(x, 'displayName', 'DisplayName', 'name') || email
//                 ).trim();

//                 const groupName = String(
//                     pick(x, 'groupName', 'GroupName') || ''
//                 ).trim();

//                 if (!email) return;

//                 const key = groupName
//                     ? `group:${groupName.toLowerCase()}`
//                     : `contact:${email.toLowerCase()}`;

//                 if (!groups.has(key)) {
//                     groups.set(key, {
//                         name: groupName || name,
//                         isGroup: Boolean(groupName),
//                         emails: []
//                     });
//                 }

//                 const group = groups.get(key);

//                 if (!group.emails.some(
//                     e => e.toLowerCase() === email.toLowerCase()
//                 )) {
//                     group.emails.push(email);
//                 }
//             });

//             box.innerHTML = [...groups.values()].map(group => `
//             <button type="button"
//                     class="mail-suggestion"
//                     data-emails="${esc(JSON.stringify(group.emails))}">
//                 <strong>${esc(group.name)}</strong>
//                 <small>
//                     ${group.isGroup
//                     ? `Group · ${group.emails.length} email(s)`
//                     : esc(group.emails[0])}
//                 </small>
//             </button>
//         `).join('');

//             box.hidden = groups.size === 0;

//             box.querySelectorAll('.mail-suggestion').forEach(btn => {
//                 btn.addEventListener('click', () => {
//                     const input = document.getElementById('mailTo');

//                     let emails = [];

//                     try {
//                         emails = JSON.parse(btn.dataset.emails || '[]');
//                     } catch {
//                         return;
//                     }

//                     const existing = (input.value || '')
//                         .split(/[;,]/)
//                         .map(e => e.trim())
//                         .filter(Boolean);

//                     const combined = [...existing];

//                     emails.forEach(email => {
//                         if (!combined.some(
//                             e => e.toLowerCase() === email.toLowerCase()
//                         )) {
//                             combined.push(email);
//                         }
//                     });

//                     input.value = combined.join('; ');
//                     input.dispatchEvent(new Event('change', {
//                         bubbles: true
//                     }));

//                     box.hidden = true;
//                     box.innerHTML = '';
//                 });
//             });
//         } catch (error) {
//             console.error('Recipient search failed:', error);
//         }
//     }


//     const suggestions = [];

//     // 1. Group suggestions
//     groups.forEach(group => {
//         if (group.isGroup && group.emails.length > 1) {
//             suggestions.push({
//                 name: group.name,
//                 emails: group.emails,
//                 isGroup: true
//             });
//         }
//     });

//     // 2. Individual email suggestions
//     rows.forEach(x => {
//         const email = String(
//             pick(x, 'emailAddress', 'EmailAddress', 'email') || ''
//         ).trim();

//         const name = String(
//             pick(x, 'displayName', 'DisplayName', 'name') || email
//         ).trim();

//         if (!email) return;

//         // Avoid duplicate individual email suggestions
//         if (!suggestions.some(s =>
//             !s.isGroup &&
//             s.emails[0].toLowerCase() === email.toLowerCase()
//         )) {
//             suggestions.push({
//                 name,
//                 emails: [email],
//                 isGroup: false
//             });
//         }
//     });

//     // 3. Render groups and individual contacts together
//     box.innerHTML = suggestions.map(item => `
//     <button type="button"
//             class="mail-suggestion"
//             data-emails="${esc(JSON.stringify(item.emails))}">
//         <strong>${esc(item.name)}</strong>
//         <small>
//             ${item.isGroup
//             ? `📁 Group · ${item.emails.length} email(s)`
//             : `✉ ${esc(item.emails[0])}`}
//         </small>
//     </button>
// `).join('');

//     box.hidden = suggestions.length === 0;

//     // 4. Select group or individual email
//     box.querySelectorAll('.mail-suggestion').forEach(btn => {
//         btn.addEventListener('click', () => {
//             const input = document.getElementById('mailTo');

//             let emails;
//             try {
//                 emails = JSON.parse(btn.dataset.emails || '[]');
//             } catch {
//                 return;
//             }

//             const existing = (input.value || '')
//                 .split(/[;,]/)
//                 .map(e => e.trim())
//                 .filter(Boolean);

//             emails.forEach(email => {
//                 if (!existing.some(
//                     e => e.toLowerCase() === email.toLowerCase()
//                 )) {
//                     existing.push(email);
//                 }
//             });

//             input.value = existing.join('; ');
//             input.dispatchEvent(new Event('change', { bubbles: true }));

//             box.hidden = true;
//             box.innerHTML = '';
//         });
    //     });

    // Tracks which selected addresses belong to which group so groups can be emailed separately.
    const selectedRecipientGroup = new Map();

    async function searchRecipients(value, targetInput) {
        const box = document.getElementById('mailSuggestions');
        if (!box || !targetInput) return;

        // const term = (value || '').trim(); hz

        const rawValue = (value || '').trim();

        // Search only the text typed after the last semicolon.
        // Previously selected email addresses remain in the input.
        const term = rawValue.split(';').pop().trim();

        if (term.length < 2) {
            box.replaceChildren();
            box.hidden = true;
            return;
        }

        try {
            const response = await apiFetch(
                `/GenerateSlip/email-recipients?searchTerm=${encodeURIComponent(term)}`,
                { cache: 'no-store' }
            );

            // Ignore stale responses if the user has typed something new
            // or switched between To and CC.
            if (
                !response.ok ||
                /* targetInput.value.trim() !== term hz */  targetInput.value.trim().split(';').pop().trim() !== term ||
                document.activeElement !== targetInput
            ) {
                return;
            }

            const data = await response.json();
            const rows = Array.isArray(data) ? data : [];

            const contacts = new Map();
            const groups = new Map();

            rows.forEach(x => {
                const email = String(
                    pick(x, 'emailAddress', 'EmailAddress', 'email') || ''
                ).trim();

                if (!email) return;

                const name = String(
                    pick(x, 'displayName', 'DisplayName', 'name') || email
                ).trim();

                const groupName = String(
                    pick(x, 'groupName', 'GroupName') || ''
                ).trim();

                const emailKey = email.toLowerCase();

                if (!contacts.has(emailKey)) {
                    contacts.set(emailKey, { name, email });
                }

                if (groupName) {
                    const groupKey = groupName.toLowerCase();

                    if (!groups.has(groupKey)) {
                        groups.set(groupKey, {
                            name: groupName,
                            emails: new Map()
                        });
                    }

                    groups.get(groupKey).emails.set(emailKey, email);
                }
            });

            const suggestions = [];

            // Show groups first.
            groups.forEach(group => {
                const emails = [...group.emails.values()];

                if (emails.length > 1) {
                    suggestions.push({
                        name: group.name,
                        detail: `📁 Group · ${emails.length} email(s)`,
                        emails,
                        isGroup: true
                    });
                }
            });

            // Then show individual contacts.
            contacts.forEach(contact => {
                suggestions.push({
                    name: contact.name,
                    detail: `✉ ${contact.email}`,
                    emails: [contact.email],
                    isGroup: false
                });
            });

            box.replaceChildren();

            suggestions.forEach(item => {
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'mail-suggestion';

                const title = document.createElement('strong');
                title.textContent = item.name;

                const detail = document.createElement('small');
                detail.textContent = item.detail;

                button.append(title, detail);

                button.addEventListener('click', () => {
                    // Always use the input that triggered this search.
                    const input = targetInput;
                    if (!input || !document.contains(input)) return;

                    // Remove the search text, e.g. "Adani", and retain
                    // only valid email addresses already entered.
                    const existing = (input.value || '')
                        .split(/[;,]/)
                        .map(x => x.trim())
                        .filter(x =>
                            x &&
                            x.toLowerCase() !== term.toLowerCase() &&
                            /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(x)
                        );

                    const unique = new Set(
                        existing.map(x => x.toLowerCase())
                    );

                    item.emails.forEach(email => {
                        const normalized = email.toLowerCase();

                        if (!unique.has(normalized)) {
                            existing.push(email);
                            unique.add(normalized);
                        }
                    });

                    // input.value = existing.join('; '); hz

                    input.value = existing.length
                        ? existing.join('; ') + '; '
                        : '';

                    // Remember the group identity for each selected address.
                    // Manually typed addresses are treated as individual recipients.
                    item.emails.forEach(email => {
                        selectedRecipientGroup.set(
                            email.toLowerCase(),
                            item.isGroup ? `group:${item.name.toLowerCase()}` : `individual:${email.toLowerCase()}`
                        );
                    });

                    input.dispatchEvent(
                        new Event('change', { bubbles: true })
                    );
                    input.dispatchEvent(
                        new Event('input', { bubbles: true })
                    );

                    box.replaceChildren();
                    box.hidden = true;
                });

                box.appendChild(button);
            });

            box.hidden = suggestions.length === 0;

        } catch (error) {
            console.error('Recipient search failed:', error);
            box.replaceChildren();
            box.hidden = true;
        }
    }
    async function searchRecipientsw1(value, targetInput) {
        const box = document.getElementById('mailSuggestions');
        if (!box) return;

        const term = (value || '').trim();

        if (term.length < 2) {
            box.innerHTML = '';
            box.hidden = true;
            return;
        }

        try {
            // Keep the existing API endpoint and JWT authentication.
            const response = await apiFetch(
                `/GenerateSlip/email-recipients?searchTerm=${encodeURIComponent(term)}`,
                { cache: 'no-store' }
            );

            if (!response.ok) {
                console.error('Recipient API failed:', response.status);
                box.innerHTML = '';
                box.hidden = true;
                return;
            }

            const data = await response.json();
            const rows = Array.isArray(data) ? data : [];

            // Keep all unique individual contacts.
            const contacts = new Map();

            // Collect unique email addresses under each group.
            const groups = new Map();

            rows.forEach(x => {
                const email = String(
                    pick(x, 'emailAddress', 'EmailAddress', 'email') || ''
                ).trim();

                if (!email) return;

                const name = String(
                    pick(x, 'displayName', 'DisplayName', 'name') || email
                ).trim();

                const groupName = String(
                    pick(x, 'groupName', 'GroupName') || ''
                ).trim();

                const emailKey = email.toLowerCase();

                if (!contacts.has(emailKey)) {
                    contacts.set(emailKey, { name, email });
                }

                if (groupName) {
                    const groupKey = groupName.toLowerCase();

                    if (!groups.has(groupKey)) {
                        groups.set(groupKey, {
                            name: groupName,
                            emails: new Map()
                        });
                    }

                    groups.get(groupKey).emails.set(emailKey, email);
                }
            });

            // Show groups first, followed by individual contacts.
            const suggestions = [];

            groups.forEach(group => {
                const emails = [...group.emails.values()];

                if (emails.length > 1) {
                    suggestions.push({
                        name: group.name,
                        detail: `📁 Group · ${emails.length} email(s)`,
                        emails,
                        isGroup: true
                    });
                }
            });

            contacts.forEach(contact => {
                suggestions.push({
                    name: contact.name,
                    detail: `✉ ${contact.email}`,
                    emails: [contact.email],
                    isGroup: false
                });
            });

            // Render safely without changing the API response.
            box.replaceChildren();

            suggestions.forEach(item => {
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'mail-suggestion';

                const title = document.createElement('strong');
                title.textContent = item.name;

                const detail = document.createElement('small');
                detail.textContent = item.detail;

                button.append(title, detail);

                button.addEventListener('click', () => {
                    // const input = document.getElementById('mailTo');
                    // const input = document.activeElement?.matches('#mailTo, #mailCc')
                    //     ? document.activeElement
                    //     : document.getElementById('mailTo');
                    // if (!input) return;

                    const input = targetInput;

                    if (!input || !document.contains(input)) return;

                    const existing = (input.value || '')
                        .split(/[;,]/)
                        .map(email => email.trim())
                        .filter(Boolean);

                    const unique = new Set(
                        existing.map(email => email.toLowerCase())
                    );

                    item.emails.forEach(email => {
                        if (!unique.has(email.toLowerCase())) {
                            existing.push(email);
                            unique.add(email.toLowerCase());
                        }
                    });

                    input.value = existing.join('; ');

                    input.dispatchEvent(
                        new Event('input', { bubbles: true })
                    );

                    input.dispatchEvent(
                        new Event('change', { bubbles: true })
                    );

                    box.replaceChildren();
                    box.hidden = true;
                });

                box.appendChild(button);
            });

            box.hidden = suggestions.length === 0;

        } catch (error) {
            console.error('Recipient search failed:', error);
            box.replaceChildren();
            box.hidden = true;
        }
    }


    async function searchRecipientsOld(value) {
        const box = document.getElementById('mailSuggestions');
        if (!box) return;
        if (!value || value.trim().length < 2) {
            box.innerHTML = '';
            box.hidden = true;
            return;
        }
        try {
            const r = await apiFetch(`/GenerateSlip/email-recipients?searchTerm=${encodeURIComponent(value.trim())}`, { cache: 'no-store' });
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


    window.connectMicrosoft365 = async function () {
        try {
            if (!window.msalReady || !window.msalInstance) {
                throw new Error(
                    'Microsoft authentication is not initialized.'
                );
            }

            const msal = await window.msalReady;

            let account = msal.getActiveAccount();

            if (!account) {
                const accounts = msal.getAllAccounts();
                account = accounts.length ? accounts[0] : null;
            }

            // First-time connection: connect the Microsoft 365 account.
            if (!account) {
                const result = await msal.loginPopup({
                    scopes: ['User.Read', 'Mail.Send']
                });

                account = result.account;

                if (!account) {
                    throw new Error(
                        'Microsoft 365 account was not selected.'
                    );
                }

                msal.setActiveAccount(account);
            } else {
                // Ensure Mail.Send authorization is available.
                try {
                    await msal.acquireTokenSilent({
                        account,
                        scopes: ['User.Read', 'Mail.Send']
                    });
                } catch (error) {
                    const result = await msal.acquireTokenPopup({
                        account,
                        scopes: ['User.Read', 'Mail.Send']
                    });

                    account = result.account || account;
                    msal.setActiveAccount(account);
                }
            }

            alert(
                'Microsoft 365 connected. You can now use Send Mail.'
            );

        } catch (error) {
            console.error('Microsoft 365 connection error:', error);

            alert(
                'Microsoft 365 connection failed: ' +
                (error.message || 'Unknown error')
            );
        }
    };

    function initMail() {

        const connectButton = document.getElementById(
            'connectMicrosoft365Button'
        );

        if (connectButton &&
            !connectButton.dataset.microsoftBound) {

            connectButton.dataset.microsoftBound = '1';

            connectButton.addEventListener('click', function () {
                window.connectMicrosoft365();
            });
        }

        const mailButton =
            document.getElementById('openMailButton') ||
            document.querySelector('[data-action="open-mail"]');

        const mailOverlay = document.getElementById('mailOverlay');
        const form = document.getElementById('emailForm');
        const mailTo = document.getElementById('mailTo');
        const mailCc = document.getElementById('mailCc');
        const error = document.getElementById('mailError');
        const sendButton = document.getElementById('sendEmail');

        // Optional user-selected files for this popup. Existing Excel/PDF controls remain unchanged.
        const additionalDocumentsInput = document.getElementById('additionalDocuments');
        const additionalDocumentsList = document.getElementById('additionalDocumentsList');
        let additionalFiles = [];

        function renderAdditionalFiles() {
            if (!additionalDocumentsList) return;
            additionalDocumentsList.replaceChildren();

            additionalFiles.forEach((file, index) => {
                const row = document.createElement('div');
                row.className = 'additional-document-item';

                const name = document.createElement('span');
                name.className = 'additional-document-name';
                name.textContent = `${file.name} (${(file.size / 1024).toFixed(1)} KB)`;

                const remove = document.createElement('button');
                remove.type = 'button';
                remove.className = 'additional-document-remove';
                remove.textContent = 'Remove ✕';
                remove.addEventListener('click', () => {
                    additionalFiles.splice(index, 1);
                    renderAdditionalFiles();
                });

                row.append(name, remove);
                additionalDocumentsList.appendChild(row);
            });
        }

        if (additionalDocumentsInput && !additionalDocumentsInput.dataset.uploadBound) {
            additionalDocumentsInput.dataset.uploadBound = '1';
            additionalDocumentsInput.addEventListener('change', () => {
                const pickedFiles = Array.from(additionalDocumentsInput.files || []);
                pickedFiles.forEach(file => {
                    const duplicate = additionalFiles.some(existing =>
                        existing.name === file.name && existing.size === file.size &&
                        existing.lastModified === file.lastModified
                    );
                    if (!duplicate) additionalFiles.push(file);
                });
                // Allow selecting the same file again after removing it.
                additionalDocumentsInput.value = '';
                renderAdditionalFiles();
            });
        }

        if (mailButton && !mailButton.dataset.mailBound) {
            mailButton.dataset.mailBound = '1';
            mailButton.addEventListener('click', window.openMailPopup);
        }

        document.addEventListener('click', function (e) {
            const button = e.target?.closest?.(
                '#openMailButton,[data-action="open-mail"]'
            );

            if (button) window.openMailPopup(e);
        });

        if (mailOverlay) {
            mailOverlay.addEventListener('click', window.closeMailPopup);
        }

        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') window.closeMailPopup();
        });

        // if (mailTo) {
        //     let timer;

        //     mailTo.addEventListener('input', function () {
        //         clearTimeout(timer);
        //         timer = setTimeout(
        //             () => searchRecipients(mailTo.value),
        //             250
        //         );
        //     });
        // }


        [mailTo, mailCc].forEach(input => {
            if (!input) return;

            let timer;

            input.addEventListener('input', function () {
                clearTimeout(timer);
                timer = setTimeout(() => {
                    // searchRecipients(input.value);
                    searchRecipients(input.value, input);
                }, 250);
            });

            input.addEventListener('focus', function () {
                input.dataset.recipientTarget = input.id;
            });
        });


        // Warn immediately if a CC address is already present in To.
        let duplicateWarningOpen = false;
        let lastDuplicateSignature = '';

        const normalizeMailAddresses = value =>
            (value || '').split(/[;,]/).map(x => x.trim()).filter(Boolean);

        function checkDuplicateToCc() {
            const toAddresses = normalizeMailAddresses(mailTo?.value);
            const ccAddresses = normalizeMailAddresses(mailCc?.value);
            const toSet = new Set(toAddresses.map(x => x.toLowerCase()));
            const duplicates = [...new Set(
                ccAddresses.filter(x => toSet.has(x.toLowerCase()))
            )];
            const signature = duplicates.map(x => x.toLowerCase()).sort().join('|');

            if (!signature) {
                lastDuplicateSignature = '';
                return;
            }
            if (signature === lastDuplicateSignature || duplicateWarningOpen) return;
            lastDuplicateSignature = signature;

            const message = `${duplicates.join(', ')} ${duplicates.length === 1 ? 'is' : 'are'} already present in To. Please remove ${duplicates.length === 1 ? 'this address' : 'these addresses'} from CC.`;

            if (window.Swal && typeof window.Swal.fire === 'function') {
                duplicateWarningOpen = true;
                window.Swal.fire({
                    icon: 'warning',
                    title: 'Duplicate Email Address',
                    text: message,
                    confirmButtonText: 'OK, I’ll Correct It',
                    confirmButtonColor: '#0638bd',
                    allowOutsideClick: false
                }).then(() => {
                    duplicateWarningOpen = false;
                    mailCc?.focus();
                }).catch(() => {
                    duplicateWarningOpen = false;
                });
            } else {
                const warning = document.getElementById('mailError');
                if (warning) {
                    warning.textContent = message;
                    warning.hidden = false;
                } else {
                    alert(message);
                }
            }
        }

        mailTo?.addEventListener('input', checkDuplicateToCc);
        mailCc?.addEventListener('input', checkDuplicateToCc);
        mailTo?.addEventListener('change', checkDuplicateToCc);
        mailCc?.addEventListener('change', checkDuplicateToCc);

        if (!form || form.dataset.mailSubmitBound) return;
        form.dataset.mailSubmitBound = '1';

        form.addEventListener('submit', async function (e) {
            e.preventDefault();

            const showError = function (message) {
                if (error) {
                    error.textContent = message;
                    error.hidden = false;
                } else {
                    alert(message);
                }
            };

            if (error) {
                error.textContent = '';
                error.hidden = true;
            }

            const to = mailTo?.value.trim() || '';
            const cc = mailCc?.value.trim() || '';
            const subject =
                document.getElementById('mailSubject')?.value.trim() || '';
            const body =
                document.getElementById('mailMessage')?.value || '';

            const attachExcel =
                document.getElementById('attachExcel')?.checked || false;
            const attachPdf =
                document.getElementById('attachPdf')?.checked || false;

            if (!validAddresses(to)) {
                showError('Please enter valid recipient email addresses.');
                mailTo?.focus();
                return;
            }

            if (cc && !validAddresses(cc)) {
                showError('Please enter valid CC email addresses.');
                mailCc?.focus();
                return;
            }

            const normalizeEmails = value =>
                value.split(/[;,]/).map(x => x.trim()).filter(Boolean);

            const toEmails = normalizeEmails(to);
            const ccEmails = normalizeEmails(cc);
            const toSet = new Set(toEmails.map(x => x.toLowerCase()));
            const duplicateCc = [...new Set(
                ccEmails.filter(email => toSet.has(email.toLowerCase()))
            )];

            if (duplicateCc.length) {
                const message =
                    `${duplicateCc.join(', ')} ${duplicateCc.length === 1 ? 'is' : 'are'} already present in To. Please remove ${duplicateCc.length === 1 ? 'this address' : 'these addresses'} from CC.`;

                if (window.Swal && typeof window.Swal.fire === 'function') {
                    await window.Swal.fire({
                        icon: 'warning',
                        title: 'Duplicate Email Address',
                        text: message,
                        confirmButtonText: 'OK, I’ll Correct It',
                        confirmButtonColor: '#0638bd',
                        allowOutsideClick: false
                    });
                } else {
                    showError(message);
                }

                mailCc?.focus();
                return;
            }

            if (!subject) {
                showError('Please enter the email subject.');
                return;
            }

            if (!attachExcel && !attachPdf && additionalFiles.length === 0) {
                showError('Please select Excel, PDF, or upload a document attachment.');
                return;
            }

            if (sendButton) {
                sendButton.disabled = true;
                sendButton.textContent = 'Sending Email...';
            }

            try {
                // Reuse the existing MSAL configuration and cached Microsoft 365 session.
                // Do not open a sign-in popup or an Outlook compose window from Send Mail.
                if (!window.msalReady || !window.msalInstance) {
                    throw new Error(
                        'Microsoft 365 connection is not initialized. Please connect Microsoft 365 first.'
                    );
                }

                const msal = await window.msalReady;
                let account = msal.getActiveAccount();

                if (!account) {
                    const accounts = msal.getAllAccounts();
                    account = accounts.length ? accounts[0] : null;
                }

                if (!account) {
                    throw new Error(
                        'Microsoft 365 is not connected in this browser. Connect your Microsoft 365 account once, then try Send Mail again.'
                    );
                }

                // Mail.Send is required for direct sending. Mail.ReadWrite alone is not enough.
                let tokenResult;
                try {
                    tokenResult = await msal.acquireTokenSilent({
                        account,
                        scopes: ['User.Read', 'Mail.Send']
                    });
                } catch (tokenError) {
                    console.error('Silent Microsoft Graph token acquisition failed:', tokenError);
                    throw new Error(
                        'Microsoft 365 authorization is required. Please connect/authorize Microsoft 365 once with the Mail.Send permission, then try again.'
                    );
                }

                if (!tokenResult?.accessToken) {
                    throw new Error('Unable to obtain Microsoft Graph access token.');
                }

                const graphHeaders = {
                    Authorization: 'Bearer ' + tokenResult.accessToken,
                    'Content-Type': 'application/json'
                };

                // Download the selected attachments through the existing JWT-protected APIs.
                async function getIarFile(format) {
                    const isExcel = format === 'xlsx';
                    const link = document.getElementById(isExcel ? 'excelLink' : 'pdfLink');

                    if (!link?.href) {
                        throw new Error(`${format.toUpperCase()} export link not found.`);
                    }

                    const response = await apiFetch(link.href, {
                        method: 'GET',
                        credentials: 'same-origin',
                        cache: 'no-store'
                    });

                    if (!response.ok) {
                        const details = await response.text().catch(() => '');
                        throw new Error(
                            `${format.toUpperCase()} export failed (${response.status}). ` +
                            details.substring(0, 200)
                        );
                    }

                    const blob = await response.blob();
                    if (!blob.size) {
                        throw new Error(`${format.toUpperCase()} export returned an empty file.`);
                    }

                    return {
                        name: isExcel
                            ? `IAR_GenerateSlip_${quoteId}.xlsx`
                            : `IAR_GenerateSlip_${quoteId}_${quotationId}.pdf`,
                        contentType: isExcel
                            ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                            : 'application/pdf',
                        blob
                    };
                }

                const files = [];
                if (attachExcel) files.push(await getIarFile('xlsx'));
                if (attachPdf) files.push(await getIarFile('pdf'));

                // Include additional documents selected from the user's computer.
                additionalFiles.forEach(file => {
                    files.push({
                        name: file.name,
                        contentType: file.type || 'application/octet-stream',
                        blob: file
                    });
                });

                // Graph's single-request sendMail attachment payload has a size limit.
                const totalAttachmentBytes = files.reduce((total, file) => total + file.blob.size, 0);
                if (totalAttachmentBytes > 2.5 * 1024 * 1024) {
                    throw new Error(
                        'The selected attachments together exceed 2.5 MB. Please select smaller files or send fewer attachments.'
                    );
                }

                function blobToBase64(blob) {
                    return new Promise((resolve, reject) => {
                        const reader = new FileReader();
                        reader.onload = () => {
                            const result = reader.result;
                            resolve(result.substring(result.indexOf(',') + 1));
                        };
                        reader.onerror = () => reject(new Error('Unable to read attachment.'));
                        reader.readAsDataURL(blob);
                    });
                }

                // Send To recipients group-wise so each group sees only its own members.
                // CC recipients receive a separate notification email listing all To addresses in its body.
                // The CC recipients are also added to each group message's actual CC field. Putting all To addresses in the CC-only message's
                // To header would also deliver that message to those To recipients again.
                const currentTo = new Set(toEmails.map(address => address.toLowerCase()));
                const safeCcEmails = [...new Set(
                    ccEmails.filter(address => !currentTo.has(address.toLowerCase()))
                )];
                const attachmentPayload = [];
                for (const file of files) {
                    attachmentPayload.push({
                        '@odata.type': '#microsoft.graph.fileAttachment',
                        name: file.name,
                        contentType: file.contentType,
                        contentBytes: await blobToBase64(file.blob)
                    });
                }

                // Build one To message per selected group. Manually entered addresses
                // and individual contact selections each get their own message.
                const recipientBatches = new Map();
                toEmails.forEach(address => {
                    const normalized = address.toLowerCase();
                    const batchKey = selectedRecipientGroup.get(normalized) || `individual:${normalized}`;
                    if (!recipientBatches.has(batchKey)) recipientBatches.set(batchKey, []);
                    const batch = recipientBatches.get(batchKey);
                    if (!batch.some(existing => existing.toLowerCase() === normalized)) {
                        batch.push(address);
                    }
                });

                async function sendGraphMessage(message) {
                    const response = await fetch(
                        'https://graph.microsoft.com/v1.0/me/sendMail',
                        {
                            method: 'POST',
                            headers: graphHeaders,
                            body: JSON.stringify({ message, saveToSentItems: true })
                        }
                    );
                    if (!response.ok) {
                        const details = (await response.text().catch(() => '')).substring(0, 500);
                        throw new Error(
                            `Microsoft 365 email sending failed (${response.status}): ${details}`
                        );
                    }
                }

                let sentToMessages = 0;
                for (const batchEmails of recipientBatches.values()) {
                    await sendGraphMessage({
                        subject,
                        body: { contentType: 'Text', content: body },
                        toRecipients: batchEmails.map(address => ({ emailAddress: { address } })),
                        // Each To group can see the selected CC recipients in the real CC field.
                        // Other groups' To addresses remain private because each group gets a separate message.
                        ccRecipients: safeCcEmails.map(address => ({ emailAddress: { address } })),
                        bccRecipients: [],
                        attachments: attachmentPayload
                    });
                    sentToMessages++;
                }

                // CC gets one separate email (not copied on every group message).
                // The full To list is included in the message body so To recipients
                // do not receive a duplicate email and group privacy stays intact.
                if (safeCcEmails.length) {
                    const allToList = toEmails.join('; ');
                    const ccBody = `${body}\n\n------------------------------\nFor reference — all To recipients selected for this email:\n${allToList}`;
                    await sendGraphMessage({
                        subject: `[CC Copy] ${subject}`,
                        body: { contentType: 'Text', content: ccBody },
                        toRecipients: safeCcEmails.map(address => ({ emailAddress: { address } })),
                        ccRecipients: [],
                        bccRecipients: [],
                        attachments: attachmentPayload
                    });
                }

                window.closeMailPopup();
                showMessage(`Email sent successfully: ${toEmails.length} To recipient(s) across ${sentToMessages} group/individual message(s)` + (safeCcEmails.length ? `, plus one separate CC copy to ${safeCcEmails.length} CC recipient(s).` : '.'), false);

            } catch (ex) {
                console.error('IAR direct email send error:', ex);
                showError(
                    'Unable to send email: ' +
                    (ex.message || 'Unknown error')
                );

            } finally {
                if (sendButton) {
                    sendButton.disabled = false;
                    sendButton.textContent = 'Send Mail';
                }
            }
        });
    }
    function initMailOld() {
        const mailButton =
            document.getElementById('openMailButton') ||
            document.querySelector('[data-action="open-mail"]');

        const mailOverlay = document.getElementById('mailOverlay');
        const form = document.getElementById('emailForm');
        const mailTo = document.getElementById('mailTo');
        const mailCc = document.getElementById('mailCc');
        const error = document.getElementById('mailError');
        const sendButton = document.getElementById('sendEmail');

        if (mailButton && !mailButton.dataset.mailBound) {
            mailButton.dataset.mailBound = '1';
            mailButton.addEventListener('click', window.openMailPopup);
        }

        document.addEventListener('click', function (e) {
            const button = e.target?.closest?.(
                '#openMailButton,[data-action="open-mail"]'
            );

            if (button) window.openMailPopup(e);
        });

        if (mailOverlay) {
            mailOverlay.addEventListener('click', window.closeMailPopup);
        }

        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') window.closeMailPopup();
        });

        if (mailTo) {
            let timer;

            mailTo.addEventListener('input', function () {
                clearTimeout(timer);
                timer = setTimeout(
                    () => searchRecipients(mailTo.value),
                    250
                );
            });
        }

        if (!form || form.dataset.mailSubmitBound) return;
        form.dataset.mailSubmitBound = '1';

        form.addEventListener('submit', async function (e) {
            e.preventDefault();

            const showError = function (message) {
                if (error) {
                    error.textContent = message;
                    error.hidden = false;
                } else {
                    alert(message);
                }
            };

            if (error) {
                error.textContent = '';
                error.hidden = true;
            }

            const to = mailTo?.value.trim() || '';
            const cc = mailCc?.value.trim() || '';
            const subject =
                document.getElementById('mailSubject')?.value.trim() || '';
            const body =
                document.getElementById('mailMessage')?.value || '';

            const attachExcel =
                document.getElementById('attachExcel')?.checked || false;
            const attachPdf =
                document.getElementById('attachPdf')?.checked || false;

            if (!validAddresses(to)) {
                showError('Please enter valid recipient email addresses.');
                mailTo?.focus();
                return;
            }

            if (cc && !validAddresses(cc)) {
                showError('Please enter valid CC email addresses.');
                mailCc?.focus();
                return;
            }

            if (!subject) {
                showError('Please enter the email subject.');
                return;
            }

            if (!attachExcel && !attachPdf) {
                showError('Please select Excel or PDF attachment.');
                return;
            }

            // Open a tab synchronously to avoid popup blocking.
            const outlookWindow = window.open('about:blank', '_blank');

            if (!outlookWindow) {
                showError('Please allow pop-ups for this website.');
                return;
            }

            if (sendButton) {
                sendButton.disabled = true;
                sendButton.textContent = 'Preparing Outlook Compose...';
            }

            try {
                // 1. Initialize MSAL.
                if (!window.msalReady || !window.msalInstance) {
                    throw new Error(
                        'Microsoft authentication is not initialized. ' +
                        'Check the existing MSAL library and msal-config.js.'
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

                    if (account) msal.setActiveAccount(account);
                }

                if (!account) {
                    throw new Error('Microsoft 365 sign-in was not completed.');
                }

                // 2. Acquire Graph access token.
                let tokenResult;

                try {
                    tokenResult = await msal.acquireTokenSilent({
                        account,
                        scopes: ['User.Read', 'Mail.ReadWrite']
                    });
                } catch (_) {
                    tokenResult = await msal.acquireTokenPopup({
                        account,
                        scopes: ['User.Read', 'Mail.ReadWrite']
                    });
                }

                if (!tokenResult?.accessToken) {
                    throw new Error('Unable to obtain Microsoft Graph access token.');
                }

                const headers = {
                    Authorization: 'Bearer ' + tokenResult.accessToken,
                    'Content-Type': 'application/json'
                };

                // 3. Normalize recipients and remove duplicate CC addresses.
                const normalizeEmails = value =>
                    value.split(/[;,]/).map(x => x.trim()).filter(Boolean);

                const toEmails = normalizeEmails(to);
                const ccEmails = normalizeEmails(cc);
                const toSet = new Set(toEmails.map(x => x.toLowerCase()));

                const ccFiltered = ccEmails.filter(
                    email => !toSet.has(email.toLowerCase())
                );

                // 4. Get selected files using existing export links.
                async function getIarFile(format) {
                    const isExcel = format === 'xlsx';
                    const link = document.getElementById(
                        isExcel ? 'excelLink' : 'pdfLink'
                    );

                    if (!link?.href) {
                        throw new Error(`${format.toUpperCase()} export link not found.`);
                    }

                    const response = await apiFetch(link.href, {
                        method: 'GET',
                        credentials: 'same-origin',
                        cache: 'no-store'
                    });

                    if (!response.ok) {
                        const details = await response.text().catch(() => '');
                        throw new Error(
                            `${format.toUpperCase()} export failed (${response.status}). ` +
                            details.substring(0, 200)
                        );
                    }

                    const blob = await response.blob();

                    if (!blob.size) {
                        throw new Error(`${format.toUpperCase()} export returned an empty file.`);
                    }

                    return {
                        name: isExcel
                            ? `IAR_GenerateSlip_${quoteId}.xlsx`
                            : `IAR_GenerateSlip_${quoteId}_${quotationId}.pdf`,
                        contentType: isExcel
                            ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                            : 'application/pdf',
                        blob
                    };
                }

                const files = [];

                if (attachExcel) files.push(await getIarFile('xlsx'));
                if (attachPdf) files.push(await getIarFile('pdf'));

                for (const file of files) {
                    if (file.blob.size > 3 * 1024 * 1024) {
                        throw new Error(
                            `${file.name} exceeds 3 MB. A Graph upload session is required.`
                        );
                    }
                }

                // 5. Create the email using Microsoft Graph.
                const graphMessage = {
                    subject,
                    body: {
                        contentType: 'Text',
                        content: body
                    },
                    toRecipients: toEmails.map(address => ({
                        emailAddress: { address }
                    })),
                    ccRecipients: ccFiltered.map(address => ({
                        emailAddress: { address }
                    }))
                };

                const createResponse = await fetch(
                    'https://graph.microsoft.com/v1.0/me/messages',
                    {
                        method: 'POST',
                        headers,
                        body: JSON.stringify(graphMessage)
                    }
                );

                if (!createResponse.ok) {
                    throw new Error(
                        'Graph message creation failed (' +
                        createResponse.status + '): ' +
                        await createResponse.text()
                    );
                }

                const draft = await createResponse.json();

                if (!draft.id) {
                    throw new Error('Microsoft Graph did not return a message ID.');
                }

                // 6. Convert files to Base64.
                function blobToBase64(blob) {
                    return new Promise((resolve, reject) => {
                        const reader = new FileReader();

                        reader.onload = () => {
                            const result = reader.result;
                            resolve(result.substring(result.indexOf(',') + 1));
                        };

                        reader.onerror = () =>
                            reject(new Error('Unable to read attachment.'));

                        reader.readAsDataURL(blob);
                    });
                }

                // 7. Attach selected files to the Graph message.
                for (const file of files) {
                    const attachmentResponse = await fetch(
                        'https://graph.microsoft.com/v1.0/me/messages/' +
                        encodeURIComponent(draft.id) + '/attachments',
                        {
                            method: 'POST',
                            headers,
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
                            `Attaching ${file.name} failed: ` +
                            await attachmentResponse.text()
                        );
                    }
                }

                // 8. Open Outlook Compose using the Graph-created message ID.
                // Do not call /send or sendMail: user sends manually.
                const composeUrl =
                    'https://outlook.office.com/mail/deeplink/compose/' +
                    encodeURIComponent(draft.id);

                outlookWindow.location.replace(composeUrl);

                window.closeMailPopup();

                showMessage(
                    'Email prepared. Review To, CC and attachments in Outlook, then click Send.',
                    false
                );

            } catch (ex) {
                console.error('IAR Microsoft Graph email error:', ex);

                if (outlookWindow && !outlookWindow.closed) {
                    outlookWindow.close();
                }

                showError(
                    'Unable to prepare Outlook email: ' +
                    (ex.message || 'Unknown error')
                );

            } finally {
                if (sendButton) {
                    sendButton.disabled = false;
                    sendButton.textContent = 'Send Mail';
                }
            }
        });
    }

// function initMail1() {
//     const mailButton =
//         document.getElementById('openMailButton') ||
//         document.querySelector('[data-action="open-mail"]');

//     const mailOverlay = document.getElementById('mailOverlay');
//     const form = document.getElementById('emailForm');
//     const mailTo = document.getElementById('mailTo');
//     const mailCc = document.getElementById('mailCc');
//     const error = document.getElementById('mailError');
//     const sendButton = document.getElementById('sendEmail');

//     // Open the existing IAR mail popup
//     if (mailButton && !mailButton.dataset.mailBound) {
//         mailButton.dataset.mailBound = '1';
//         mailButton.addEventListener('click', window.openMailPopup);
//     }

//     document.addEventListener('click', function (e) {
//         const button = e.target?.closest?.(
//             '#openMailButton,[data-action="open-mail"]'
//         );

//         if (button) {
//             window.openMailPopup(e);
//         }
//     });

//     if (mailOverlay) {
//         mailOverlay.addEventListener(
//             'click',
//             window.closeMailPopup
//         );
//     }

//     document.addEventListener('keydown', function (e) {
//         if (e.key === 'Escape') {
//             window.closeMailPopup();
//         }
//     });

//     // Existing recipient search
//     if (mailTo) {
//         let timer;

//         mailTo.addEventListener('input', function () {
//             clearTimeout(timer);
//             timer = setTimeout(
//                 () => searchRecipients(mailTo.value),
//                 250
//             );
//         });
//     }

//     if (!form || form.dataset.mailSubmitBound) return;
//     form.dataset.mailSubmitBound = '1';

//     form.addEventListener('submit', async function (e) {
//         e.preventDefault();

//         const showError = function (message) {
//             if (error) {
//                 error.textContent = message;
//                 error.hidden = false;
//             } else {
//                 alert(message);
//             }
//         };

//         if (error) {
//             error.textContent = '';
//             error.hidden = true;
//         }

//         const to = mailTo?.value.trim() || '';
//         const cc = mailCc?.value.trim() || '';
//         const subject =
//             document.getElementById('mailSubject')?.value.trim() || '';
//         const body =
//             document.getElementById('mailMessage')?.value || '';

//         const attachExcel =
//             document.getElementById('attachExcel')?.checked || false;
//         const attachPdf =
//             document.getElementById('attachPdf')?.checked || false;

//         if (!validAddresses(to)) {
//             showError('Please enter valid recipient email addresses.');
//             mailTo?.focus();
//             return;
//         }

//         if (cc && !validAddresses(cc)) {
//             showError('Please enter valid CC email addresses.');
//             mailCc?.focus();
//             return;
//         }

//         if (!subject) {
//             showError('Please enter the email subject.');
//             return;
//         }

//         if (!attachExcel && !attachPdf) {
//             showError('Please select Excel or PDF attachment.');
//             return;
//         }

//         // Open a tab synchronously to avoid popup blocking
//         const outlookWindow = window.open('about:blank', '_blank');

//         if (!outlookWindow) {
//             showError('Please allow pop-ups for this website.');
//             return;
//         }

//         if (sendButton) {
//             sendButton.disabled = true;
//             sendButton.textContent = 'Preparing Outlook Compose...';
//         }

//         try {
//             // 1. Initialize MSAL — same approach as PEEI
//             if (!window.msalReady || !window.msalInstance) {
//                 throw new Error(
//                     'Microsoft authentication is not initialized. ' +
//                     'Check the existing MSAL library and msal-config.js.'
//                 );
//             }

//             const msal = await window.msalReady;

//             let account = msal.getActiveAccount();

//             if (!account) {
//                 const accounts = msal.getAllAccounts();
//                 account = accounts.length ? accounts[0] : null;
//             }

//             if (!account) {
//                 const loginResult = await msal.loginPopup({
//                     scopes: ['User.Read', 'Mail.ReadWrite']
//                 });

//                 account = loginResult.account;

//                 if (account) {
//                     msal.setActiveAccount(account);
//                 }
//             }

//             if (!account) {
//                 throw new Error('Microsoft 365 sign-in was not completed.');
//             }

//             // 2. Acquire Microsoft Graph token
//             let tokenResult;

//             try {
//                 tokenResult = await msal.acquireTokenSilent({
//                     account: account,
//                     scopes: ['User.Read', 'Mail.ReadWrite']
//                 });
//             } catch (_) {
//                 tokenResult = await msal.acquireTokenPopup({
//                     account: account,
//                     scopes: ['User.Read', 'Mail.ReadWrite']
//                 });
//             }

//             if (!tokenResult?.accessToken) {
//                 throw new Error(
//                     'Unable to obtain Microsoft Graph access token.'
//                 );
//             }

//             const headers = {
//                 Authorization: 'Bearer ' + tokenResult.accessToken,
//                 'Content-Type': 'application/json'
//             };

//             // 3. Normalize To and CC addresses
//             const normalizeEmails = value =>
//                 value.split(/[;,]/)
//                     .map(email => email.trim())
//                     .filter(Boolean);

//             const toEmails = normalizeEmails(to);
//             const ccEmails = normalizeEmails(cc);

//             // Avoid duplicate recipients in CC
//             const toSet = new Set(
//                 toEmails.map(email => email.toLowerCase())
//             );

//             const ccFiltered = ccEmails.filter(
//                 email => !toSet.has(email.toLowerCase())
//             );


//             async function getIarFile(format) {
//                 const isExcel = format === 'xlsx';

//                 const linkId = isExcel ? 'excelLink' : 'pdfLink';
//                 const link = document.getElementById(linkId);

//                 if (!link || !link.href) {
//                     throw new Error(`${format.toUpperCase()} export link not found.`);
//                 }

//                 // Use the existing IAR export link; do not build a new route.
//                 const response = await fetch(link.href, {
//                     method: 'GET',
//                     credentials: 'same-origin',
//                     cache: 'no-store'
//                 });

//                 if (!response.ok) {
//                     const details = await response.text().catch(() => '');

//                     throw new Error(
//                         `${format.toUpperCase()} export failed (${response.status}). ` +
//                         `URL: ${link.href}. ` +
//                         details.substring(0, 150)
//                     );
//                 }

//                 const blob = await response.blob();

//                 if (!blob.size) {
//                     throw new Error(`${format.toUpperCase()} export returned an empty file.`);
//                 }

//                 return {
//                     name: isExcel
//                         ? `IAR_GenerateSlip_${quoteId}.xlsx`
//                         : `IAR_GenerateSlip_${quoteId}_${quotationId}.pdf`,

//                     contentType: isExcel
//                         ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
//                         : 'application/pdf',

//                     blob: blob
//                 };
//             }


//             const files = [];

//             if (attachExcel) {
//                 files.push(await getIarFile('excel'));
//             }

//             if (attachPdf) {
//                 files.push(await getIarFile('pdf'));
//             }

//             // Simple Graph attachment endpoint supports files up to 3 MB
//             const maxAttachmentSize = 3 * 1024 * 1024;

//             for (const file of files) {
//                 if (file.blob.size > maxAttachmentSize) {
//                     throw new Error(
//                         `${ file.name } exceeds 3 MB. ` +
//                         'A Microsoft Graph upload session is required for larger files.'
//                     );
//                 }
//             }

//             // 5. Create message with To and CC using Graph
//             const graphMessage = {
//                 subject: subject,
//                 body: {
//                     contentType: 'Text',
//                     content: body
//                 },
//                 toRecipients: toEmails.map(email => ({
//                     emailAddress: { address: email }
//                 })),
//                 ccRecipients: ccFiltered.map(email => ({
//                     emailAddress: { address: email }
//                 }))
//             };

//             const createResponse = await fetch(
//                 'https://graph.microsoft.com/v1.0/me/messages',
//                 {
//                     method: 'POST',
//                     headers: headers,
//                     body: JSON.stringify(graphMessage)
//                 }
//             );

//             if (!createResponse.ok) {
//                 throw new Error(
//                     'Microsoft Graph message creation failed (' +
//                     createResponse.status + '): ' +
//                     await createResponse.text()
//                 );
//             }

//             const draft = await createResponse.json();

//             if (!draft.id) {
//                 throw new Error('Microsoft Graph did not return a message ID.');
//             }

//             // 6. Convert selected files to Base64
//             function blobToBase64(blob) {
//                 return new Promise((resolve, reject) => {
//                     const reader = new FileReader();

//                     reader.onload = function () {
//                         const dataUrl = reader.result;
//                         resolve(dataUrl.substring(dataUrl.indexOf(',') + 1));
//                     };

//                     reader.onerror = function () {
//                         reject(new Error('Unable to read attachment.'));
//                     };

//                     reader.readAsDataURL(blob);
//                 });
//             }

//             // 7. Attach Excel/PDF to the Graph message
//             for (const file of files) {
//                 const attachment = {
//                     '@odata.type': '#microsoft.graph.fileAttachment',
//                     name: file.name,
//                     contentType: file.contentType,
//                     contentBytes: await blobToBase64(file.blob)
//                 };

//                 const attachmentResponse = await fetch(
//                     'https://graph.microsoft.com/v1.0/me/messages/' +
//                     encodeURIComponent(draft.id) +
//                     '/attachments',
//                     {
//                         method: 'POST',
//                         headers: headers,
//                         body: JSON.stringify(attachment)
//                     }
//                 );

//                 if (!attachmentResponse.ok) {
//                     throw new Error(
//                         `Attaching ${ file.name } failed(` +
//                         attachmentResponse.status + '): ' +
//                         await attachmentResponse.text()
//                     );
//                 }
//             }

// // 8. Verify the saved Graph message and open it in Outlook.
// const messageResponse = await fetch(
//     'https://graph.microsoft.com/v1.0/me/messages/' +
//     encodeURIComponent(draft.id) +
//     '?$select=id,webLink,isDraft,toRecipients,ccRecipients,hasAttachments',
//     {
//         method: 'GET',
//         headers: {
//             Authorization: 'Bearer ' + tokenResult.accessToken
//         },
//         cache: 'no-store'
//     }
// );

// if (!messageResponse.ok) {
//     throw new Error(
//         'Unable to retrieve saved email (' +
//         messageResponse.status + '): ' +
//         await messageResponse.text()
//     );
// }

// const savedMessage = await messageResponse.json();

// if (!savedMessage.isDraft) {
//     throw new Error(
//         'The email is not in draft status. Please verify it in Outlook.'
//     );
// }

// // Verify CC was saved by Microsoft Graph.
// const savedCc = savedMessage.ccRecipients || [];
// const expectedCc = ccFiltered.map(email => email.toLowerCase());

// const missingCc = expectedCc.filter(expected =>
//     !savedCc.some(recipient =>
//         recipient.emailAddress?.address?.toLowerCase() === expected
//     )
// );

// if (missingCc.length > 0) {
//     throw new Error(
//         'The draft was saved, but these CC addresses were not found: ' +
//         missingCc.join(', ') +
//         '. Please check the saved message in Outlook.'
//     );
// }

// if (files.length > 0 && !savedMessage.hasAttachments) {
//     throw new Error(
//         'The draft was saved, but Outlook does not report its attachments.'
//     );
// }

// if (!savedMessage.webLink) {
//     throw new Error(
//         'Microsoft Graph did not return the Outlook message link.'
//     );
// }

// // Open the actual saved message; do not send it automatically.
// outlookWindow.location.replace(savedMessage.webLink);

// window.closeMailPopup();

// showMessage(
//     'Email saved in Outlook. Verify recipients and attachments, then click Send.',
//     false
// );

//         } catch (ex) {
//             console.error('IAR Microsoft Graph email error:', ex);

//             if (outlookWindow && !outlookWindow.closed) {
//                 outlookWindow.close();
//             }

//             showError(
//                 'Unable to prepare Outlook email: ' +
//                 (ex.message || 'Unknown error')
//             );

//         } finally {
//             if (sendButton) {
//                 sendButton.disabled = false;
//                 sendButton.textContent = 'Send Mail';
//             }
//         }
//     });
// }


//     function initMailOld() {
//         // Wire by id, data-action and delegated click so the button works even
//         // when the page is loaded/re-rendered after DOMContentLoaded.
//         const mailButton = document.getElementById('openMailButton') || document.querySelector('[data-action="open-mail"]');
//         if (mailButton && !mailButton.dataset.mailBound) {
//             mailButton.dataset.mailBound = '1';
//             mailButton.addEventListener('click', window.openMailPopup);
//         }
//         document.addEventListener('click', function (e) {
//             const button = e.target && e.target.closest ? e.target.closest('#openMailButton,[data-action="open-mail"]') : null;
//             if (button) window.openMailPopup(e);
//         });

//         const mailOverlay = document.getElementById('mailOverlay');
//         if (mailOverlay) {
//             mailOverlay.addEventListener('click', window.closeMailPopup);
//         }

//         document.addEventListener('keydown', function (e) {
//             if (e.key === 'Escape') window.closeMailPopup();
//         });

//         const form = document.getElementById('emailForm');
//         const mailTo = document.getElementById('mailTo');
//         const mailCc = document.getElementById('mailCc');
//         const error = document.getElementById('mailError');
//         const sendButton = document.getElementById('sendEmail');

//         if (mailTo) {
//             let timer;
//             mailTo.addEventListener('input', function () {
//                 clearTimeout(timer);
//                 timer = setTimeout(() => searchRecipients(mailTo.value), 250);
//             });
//         }


// if (form) {
//     form.addEventListener('submit', async function (e) {
//         e.preventDefault();

//         error.hidden = true;
//         error.textContent = '';

//         const to = mailTo.value.trim();
//         const cc = mailCc.value.trim();
//         const subject = document.getElementById('mailSubject').value.trim();
//         const message = document.getElementById('mailMessage').value;

//         if (!validAddresses(to)) {
//             error.textContent = 'Please enter valid To email addresses.';
//             error.hidden = false;
//             mailTo.focus();
//             return;
//         }

//         if (cc && !validAddresses(cc)) {
//             error.textContent = 'Please enter valid CC email addresses.';
//             error.hidden = false;
//             mailCc.focus();
//             return;
//         }

//         if (!subject) {
//             error.textContent = 'Please enter the email subject.';
//             error.hidden = false;
//             return;
//         }

//         const attachExcel = document.getElementById('attachExcel')?.checked;
//         const attachPdf = document.getElementById('attachPdf')?.checked;

//         if (!attachExcel && !attachPdf) {
//             error.textContent = 'Select Excel or PDF attachment.';
//             error.hidden = false;
//             return;
//         }

//         // Open a tab immediately to avoid popup blocking.
//         const outlookWindow = window.open('about:blank', '_blank');

//         if (!outlookWindow) {
//             error.textContent = 'Please allow pop-ups for this website.';
//             error.hidden = false;
//             return;
//         }

//         sendButton.disabled = true;
//         sendButton.textContent = 'Preparing Email...';

//         try {
//             // 1. Initialize MSAL.
//             if (!window.msal || !window.msalReady) {
//                 throw new Error(
//                     'MSAL is not configured. Load MSAL and msal-config.js.'
//                 );
//             }

//             const msal = await window.msalReady;

//             let account = msal.getActiveAccount();

//             if (!account) {
//                 const accounts = msal.getAllAccounts();
//                 account = accounts.length ? accounts[0] : null;
//             }

//             if (!account) {
//                 const login = await msal.loginPopup({
//                     scopes: ['User.Read', 'Mail.ReadWrite']
//                 });

//                 account = login.account;

//                 if (account) {
//                     msal.setActiveAccount(account);
//                 }
//             }

//             if (!account) {
//                 throw new Error('Microsoft 365 sign-in was not completed.');
//             }

//             // 2. Get Graph access token.
//             let tokenResult;

//             try {
//                 tokenResult = await msal.acquireTokenSilent({
//                     account,
//                     scopes: ['User.Read', 'Mail.ReadWrite']
//                 });
//             } catch (_) {
//                 tokenResult = await msal.acquireTokenPopup({
//                     account,
//                     scopes: ['User.Read', 'Mail.ReadWrite']
//                 });
//             }

//             const accessToken = tokenResult?.accessToken;

//             if (!accessToken) {
//                 throw new Error('Unable to obtain Microsoft Graph token.');
//             }

//             const graphHeaders = {
//                 Authorization: `Bearer ${accessToken}`,
//                 'Content-Type': 'application/json'
//             };

//             const normalizeEmails = value =>
//                 value.split(/[;,]/).map(x => x.trim()).filter(Boolean);

//             const toEmails = normalizeEmails(to);
//             let ccEmails = normalizeEmails(cc);

//             const toSet = new Set(toEmails.map(x => x.toLowerCase()));

//             ccEmails = ccEmails.filter(x => !toSet.has(x.toLowerCase()));


//             // async function getIarFile(format) {
//             //     const linkId = format === "excel" ? "excelLink" : "pdfLink";
//             //     const link = document.getElementById(linkId);

//             //     if (!link || !link.href) {
//             //         throw new Error(
//             //             `${format.toUpperCase()} export link not found.`
//             //         );
//             //     }

//             //     // Reuse the existing IAR export URL without changing its route.
//             //     const url = new URL(link.href, window.location.origin);

//             //     // Ensure the current quotation IDs are passed correctly.
//             //     url.searchParams.set("quoteId", String(quoteId));
//             //     url.searchParams.set("quotationId", String(quotationId));
//             //     url.searchParams.set("productId", String(productId));

//             //     const response = await fetch(url.toString(), {
//             //         method: "GET",
//             //         credentials: "same-origin",
//             //         cache: "no-store"
//             //     });

//             //     if (!response.ok) {
//             //         const errorText = await response.text().catch(() => "");
//             //         throw new Error(
//             //             `${format.toUpperCase()} generation failed (${response.status}).` +
//             //             (errorText ? ` ${errorText.substring(0, 200)}` : "")
//             //         );
//             //     }

//             //     const blob = await response.blob();

//             //     if (!blob.size) {
//             //         throw new Error(`${format.toUpperCase()} export returned an empty file.`);
//             //     }

//             //     return {
//             //         blob,
//             //         fileName: format === "excel"
//             //             ? `IAR_GenerateSlip_${quoteId}.xlsx`
//             //             : `IAR_GenerateSlip_${quoteId}_${quotationId}.pdf`,
//             //         contentType: format === "excel"
//             //             ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
//             //             : "application/pdf"
//             //     };
//             // }

//             // 3. Download selected IAR files without triggering downloads. hz
//             async function getIarFile(format) {
//                 const endpoint = format === 'xlsx'
//                     ? '/GenerateSlip/ExportExcel'
//                     : '/GenerateSlip/ExportPdf';

//                 const url = endpoint +
//                     `?quoteId=${encodeURIComponent(quoteId)}` +
//                     `&quotationId=${encodeURIComponent(quotationId)}` +
//                     `&productId=${encodeURIComponent(productId)}`;

//                 const response = await fetch(url, {
//                     method: 'GET',
//                     credentials: 'same-origin',
//                     cache: 'no-store'
//                 });

//                 if (!response.ok) {
//                     throw new Error(
//                         `${format.toUpperCase()} export failed (${response.status}).`
//                     );
//                 }

//                 const blob = await response.blob();

//                 if (!blob.size) {
//                     throw new Error(`${format.toUpperCase()} file is empty.`);
//                 }

//                 const linkId = format === 'xlsx' ? 'excelLink' : 'pdfLink';
//                 const link = document.getElementById(linkId);

//                 const fileName = link?.href
//                     ? (format === 'xlsx'
//                         ? `IAR_GenerateSlip_${quoteId}.xlsx`
//                         : `IAR_GenerateSlip_${quoteId}.pdf`)
//                     : `IAR_GenerateSlip_${quoteId}.${format}`;

//                 return {
//                     name: fileName,
//                     contentType: format === 'xlsx'
//                         ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
//                         : 'application/pdf',
//                     blob
//                 };
//             }

//             const files = [];

//             if (attachExcel) {
//                 files.push(await getIarFile('xlsx'));
//             }

//             if (attachPdf) {
//                 files.push(await getIarFile('pdf'));
//             }

//             // Simple Graph attachment endpoint limit: 3 MB per file.
//             for (const file of files) {
//                 if (file.blob.size > 3 * 1024 * 1024) {
//                     throw new Error(
//                         `${file.name} exceeds 3 MB. A Graph upload session is required.`
//                     );
//                 }
//             }

//             // 4. Create email draft.
//             const createResponse = await fetch(
//                 'https://graph.microsoft.com/v1.0/me/messages',
//                 {
//                     method: 'POST',
//                     headers: graphHeaders,
//                     body: JSON.stringify({
//                         subject,
//                         body: {
//                             contentType: 'Text',
//                             content: message
//                         },
//                         toRecipients: toEmails.map(address => ({
//                             emailAddress: { address }
//                         })),
//                         ccRecipients: ccEmails.map(address => ({
//                             emailAddress: { address }
//                         }))
//                     })
//                 }
//             );

//             if (!createResponse.ok) {
//                 throw new Error(
//                     `Email preparation failed (${createResponse.status}): ` +
//                     await createResponse.text()
//                 );
//             }

//             const draft = await createResponse.json();

//             if (!draft.id) {
//                 throw new Error('Outlook did not return the email ID.');
//             }

//             // 5. Convert files to Base64.
//             function blobToBase64(blob) {
//                 return new Promise((resolve, reject) => {
//                     const reader = new FileReader();

//                     reader.onload = () => {
//                         const result = reader.result;
//                         resolve(result.substring(result.indexOf(',') + 1));
//                     };

//                     reader.onerror = () =>
//                         reject(new Error('Unable to read attachment.'));

//                     reader.readAsDataURL(blob);
//                 });
//             }

//             // 6. Attach selected files to the saved message.
//             for (const file of files) {
//                 const attachmentResponse = await fetch(
//                     'https://graph.microsoft.com/v1.0/me/messages/' +
//                     encodeURIComponent(draft.id) + '/attachments',
//                     {
//                         method: 'POST',
//                         headers: graphHeaders,
//                         body: JSON.stringify({
//                             '@odata.type': '#microsoft.graph.fileAttachment',
//                             name: file.name,
//                             contentType: file.contentType,
//                             contentBytes: await blobToBase64(file.blob)
//                         })
//                     }
//                 );

//                 if (!attachmentResponse.ok) {
//                     throw new Error(
//                         `Could not attach ${file.name}: ` +
//                         await attachmentResponse.text()
//                     );
//                 }
//             }

//             // 7. Open the saved Outlook message.
//             // This may open the message view; compose-mode behavior
//             // depends on the Outlook Web client.
//             const messageResponse = await fetch(
//                 'https://graph.microsoft.com/v1.0/me/messages/' +
//                 encodeURIComponent(draft.id) +
//                 '?$select=id,webLink',
//                 {
//                     headers: {
//                         Authorization: `Bearer ${accessToken}`
//                     }
//                 }
//             );

//             if (!messageResponse.ok) {
//                 throw new Error(
//                     'Files were attached, but Outlook link retrieval failed.'
//                 );
//             }

//             const savedMessage = await messageResponse.json();

//             if (!savedMessage.webLink) {
//                 throw new Error('Outlook did not return a message link.');
//             }

//             closeMailPopup();

//             outlookWindow.location.replace(savedMessage.webLink);

//             if (window.Swal) {
//                 await window.Swal.fire({
//                     icon: 'success',
//                     title: 'IAR Email Prepared',
//                     text:
//                         'Selected attachments are added. Review the email in Outlook and click Send.',
//                     confirmButtonColor: '#2a6ab1'
//                 });
//             }
//         } catch (ex) {
//             console.error('IAR Outlook email error:', ex);

//             if (!outlookWindow.closed) {
//                 outlookWindow.close();
//             }

//             error.textContent =
//                 ex.message || 'Unable to prepare Outlook email.';
//             error.hidden = false;
//         } finally {
//             sendButton.disabled = false;
//             sendButton.textContent = 'Send Mail';
//         }
//     });
// }


    //     }




    // Separate Send to Insurance Company popup
    function initInsuranceCompanyPopup() {
        const openBtn = document.getElementById('openInsuranceCompanyButton');
        const overlay = document.getElementById('insuranceCompanyOverlay');
        const popup = document.getElementById('insuranceCompanyPopup');

        const closeBtn = document.getElementById('closeInsuranceCompanyPopup');
        const cancelBtn = document.getElementById('cancelInsuranceCompanyPopup');

        if (!openBtn || !overlay || !popup) return;


        let insuranceCompaniesLoaded = false;


        async function loadInsuranceCompanies() {
            const select = document.getElementById('insuranceCompanySelect');

            // New dropdown HTML validation
            if (!select) {
                console.error('insuranceCompanySelect dropdown not found in HTML.');
                return;
            }

            if (insuranceCompaniesLoaded) return;

            select.innerHTML = '<option value="">Loading insurance companies...</option>';

            try {
                // const response = await apiFetch('/api/cgl/insurance-companies');

                const response = await apiFetch(
                    '/api/insurance-company-rfq/companies'
                );

                if (!response.ok) {
                    throw new Error('Unable to load insurance companies.');
                }

                const result = await response.json();

                const companies = Array.isArray(result)
                    ? result
                    : result.data || result.items || result.companies || [];

                select.innerHTML = '';

                const defaultOption = document.createElement('option');
                defaultOption.value = '';
                defaultOption.textContent = 'Select Insurance Company';
                select.appendChild(defaultOption);

                companies.forEach(company => {
                    const id = pick(company, 'companyId', 'CompanyId');
                    const name = pick(company, 'companyName', 'CompanyName');

                    if (id == null || !name) return;

                    const option = document.createElement('option');
                    option.value = String(id);
                    option.textContent = String(name);

                    select.appendChild(option);
                });

                if (select.options.length === 1) {
                    select.options[0].textContent = 'No insurance companies found.';
                }

                insuranceCompaniesLoaded = true;

            } catch (error) {
                console.error('IAR insurance company loading error:', error);

                select.innerHTML = '<option value="">Unable to load insurance companies</option>';
            }
        }


        async function loadInsuranceCompanyRecipients() {
            const select = document.getElementById('insuranceCompanySelect');
            const container = document.getElementById('insuranceCompanyRecipients');
            const status = document.getElementById('insuranceCompanyMessage');

            const companyId = select.value;
            container.textContent = '';

            if (!companyId) {
                container.textContent = 'Select an insurance company first.';
                return;
            }

            container.textContent = 'Loading recipients...';
            if (status) status.textContent = '';

            try {
                // const response = await apiFetch(
                //     `/api/cgl/insurance-companies/${encodeURIComponent(companyId)}/recipients`,
                //     { cache: 'no-store' }
                // );

                const response = await apiFetch(
                    `/api/insurance-company-rfq/companies/${encodeURIComponent(companyId)}/recipients`,
                    { cache: 'no-store' }
                );

                if (!response.ok) {
                    throw new Error(`Unable to load recipients (${response.status}).`);
                }

                const result = await response.json();

                const recipients = Array.isArray(result) ? result
                    : Array.isArray(result?.data) ? result.data
                        : Array.isArray(result?.recipients) ? result.recipients
                            : Array.isArray(result?.items) ? result.items
                                : [];

                container.replaceChildren();

                if (!recipients.length) {
                    container.textContent = 'No active recipients found for this company.';
                    return;
                }

                recipients.forEach(recipient => {
                    const loginId = pick(recipient, 'loginId', 'LoginId', 'loginID');
                    const email = pick(recipient, 'email', 'Email', 'loginEmail', 'LoginEmail');
                    const userName = pick(recipient, 'userName', 'UserName', 'loginName', 'LoginName');
                    const portalUrl = pick(recipient, 'portalUrl', 'PortalUrl');

                    if (loginId === '' || loginId == null) return;

                    const label = document.createElement('label');
                    label.style.cssText =
                        'display:flex;gap:8px;align-items:center;margin:7px 0;';

                    const checkbox = document.createElement('input');
                    checkbox.type = 'checkbox';
                    checkbox.className = 'insurance-company-recipient';
                    checkbox.value = String(loginId);
                    checkbox.dataset.email = String(email || '');
                    checkbox.dataset.loginPassword = String(
                        pick(recipient, 'loginPassword', 'LoginPassword') || ''
                    );
                    checkbox.dataset.portalUrl = String(portalUrl || '');
                    checkbox.dataset.loginName = String(userName || '');
                    const text = document.createElement('span');
                    text.textContent = `${userName || loginId} (${email || 'No email'})`;

                    label.append(checkbox, text);
                    container.appendChild(label);
                });

                if (!container.children.length) {
                    container.textContent = 'No valid recipient records found.';
                }

            } catch (error) {
                console.error('IAR recipient loading error:', error);
                container.textContent = 'Unable to load recipients.';
                if (status) status.textContent = error.message;
            }
        }


        function openPopup() {
            loadInsuranceCompanies();
            overlay.hidden = false;
            popup.hidden = false;
            overlay.style.display = 'block';
            popup.style.display = 'block';
            popup.setAttribute('aria-hidden', 'false');
        }

        function closePopup() {
            overlay.hidden = true;
            popup.hidden = true;
            overlay.style.display = 'none';
            popup.style.display = 'none';
            popup.setAttribute('aria-hidden', 'true');
        }

        document.getElementById('insuranceCompanySelect')
            ?.addEventListener('change', loadInsuranceCompanyRecipients);

        // sendRfqBtn?.addEventListener('click', async function () {
        //     const companyId = document.getElementById('insuranceCompanySelect')?.value;

        //     const selectedRecipients = document.querySelectorAll(
        //         '#insuranceCompanyRecipients .insurance-company-recipient:checked'
        //     );

        //     if (!companyId) {
        //         alert('Please select an insurance company.');
        //         return;
        //     }

        //     if (!selectedRecipients.length) {
        //         alert('Please select at least one recipient.');
        //         return;
        //     }

        //     console.log('Selected Company ID:', companyId);
        //     console.log(
        //         'Selected Recipient Login IDs:',
        //         Array.from(selectedRecipients).map(cb => cb.value)
        //     );
        // });


        const selectAllBtn = document.getElementById('insuranceCompanySelectAll');
        const sendRfqBtn = document.getElementById('sendToInsuranceCompanyButton');

        // sendRfqBtn?.addEventListener('click', async function () {
        //     const companyId = document.getElementById('insuranceCompanySelect')?.value;

        //     const selectedRecipients = document.querySelectorAll(
        //         '#insuranceCompanyRecipients .insurance-company-recipient:checked'
        //     );

        //     if (!companyId) {
        //         alert('Please select an insurance company.');
        //         return;
        //     }

        //     if (!selectedRecipients.length) {
        //         alert('Please select at least one recipient.');
        //         return;
        //     }

        //     console.log('Selected Company ID:', companyId);
        //     console.log(
        //         'Selected Recipient Login IDs:',
        //         Array.from(selectedRecipients).map(cb => cb.value)
        //     );
        // });


        async function sendRfqToInsuranceCompany() {
            const companyId = Number(
                document.getElementById('insuranceCompanySelect')?.value || 0
            );

            const selected = Array.from(
                document.querySelectorAll(
                    '#insuranceCompanyRecipients .insurance-company-recipient:checked'
                )
            );

            const recipientLoginIds = selected.map(cb => Number(cb.value));
            const recipientEmails = selected.map(cb =>
                String(cb.dataset.email || '').trim()
            );

            const status = document.getElementById('insuranceCompanyMessage');

            const sendButton = document.getElementById(
                'sendToInsuranceCompanyButton'
            );

            const setStatus = message => {
                if (status) status.textContent = message;
            };

            if (!companyId) {
                setStatus('Please select an insurance company.');
                return;
            }

            if (!selected.length || recipientEmails.some(email => !email)) {
                setStatus('Please select valid recipients with email addresses.');
                return;
            }

            if (!quoteId || !quotationId) {
                setStatus('Quote ID or Quotation ID is missing.');
                return;
            }

            if (!loginId || Number(loginId) <= 0) {
                setStatus('Application session expired. Please login again.');
                return;
            }

            sendButton.disabled = true;
            sendButton.textContent = 'Sending...';

            try {
                if (!window.msalReady || !window.msalInstance) {
                    throw new Error('Microsoft authentication is not initialized.');
                }

                const msal = await window.msalReady;

                let account = msal.getActiveAccount();

                if (!account) {
                    const accounts = msal.getAllAccounts();
                    account = accounts.length ? accounts[0] : null;
                }

                if (!account) {
                    const result = await msal.loginPopup({
                        scopes: ['User.Read', 'Mail.Send']
                    });

                    account = result.account;

                    if (account) msal.setActiveAccount(account);
                }

                if (!account) {
                    throw new Error('Microsoft 365 sign-in was not completed.');
                }

                let tokenResult;

                try {
                    tokenResult = await msal.acquireTokenSilent({
                        account,
                        scopes: ['User.Read', 'Mail.Send']
                    });
                } catch (_) {
                    tokenResult = await msal.acquireTokenPopup({
                        account,
                        scopes: ['User.Read', 'Mail.Send']
                    });
                }

                if (!tokenResult?.accessToken) {
                    throw new Error('Unable to obtain Microsoft Graph access token.');
                }

                async function getIarFile(format) {
                    const isExcel = format === 'xlsx';

                    const link = document.getElementById(
                        isExcel ? 'excelLink' : 'pdfLink'
                    );

                    if (!link?.href) {
                        throw new Error(`${format.toUpperCase()} export link not found.`);
                    }

                    const response = await apiFetch(link.href, {
                        method: 'GET',
                        credentials: 'same-origin',
                        cache: 'no-store'
                    });

                    if (!response.ok) {
                        const details = await response.text().catch(() => '');
                        throw new Error(
                            `${format.toUpperCase()} export failed (${response.status}): ${details.substring(0, 300)}`
                        );
                    }

                    const blob = await response.blob();

                    if (!blob.size) {
                        throw new Error(`${format.toUpperCase()} file is empty.`);
                    }

                    return {
                        name: isExcel
                            ? `IAR_GenerateSlip_${quoteId}.xlsx`
                            : `IAR_GenerateSlip_${quoteId}_${quotationId}.pdf`,
                        contentType: isExcel
                            ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                            : 'application/pdf',
                        blob
                    };
                }

                const files = [
                    await getIarFile('xlsx'),
                    await getIarFile('pdf')
                ];

                const totalBytes = files.reduce(
                    (sum, file) => sum + file.blob.size, 0
                );

                if (totalBytes > 2.5 * 1024 * 1024) {
                    throw new Error('Excel and PDF attachments exceed 2.5 MB.');
                }

                function blobToBase64(blob) {
                    return new Promise((resolve, reject) => {
                        const reader = new FileReader();

                        reader.onload = () => {
                            const result = reader.result;
                            resolve(result.substring(result.indexOf(',') + 1));
                        };

                        reader.onerror = () =>
                            reject(new Error('Unable to read attachment.'));

                        reader.readAsDataURL(blob);
                    });
                }

                const attachments = await Promise.all(
                    files.map(async file => ({
                        '@odata.type': '#microsoft.graph.fileAttachment',
                        name: file.name,
                        contentType: file.contentType,
                        contentBytes: await blobToBase64(file.blob)
                    }))
                );

                const uniqueNumber =
                    document.querySelector('#rfqContent .rfq span')
                        ?.textContent?.trim() || String(quoteId);

                const subject = `IAR RFQ - ${uniqueNumber}`;

                // const body =
                //     `Dear Insurance Company,\n\n` +
                //     `Please find attached the IAR quotation slip in PDF and Excel format.\n\n` +
                //     `Quote Number: ${uniqueNumber}\n\n` +
                //     `Kindly review the details and share your quotation.\n\n` +
                //     `Regards,\nArron Insurance Brokers Private Limited`;
                const portalUrl = selected[0]?.dataset.portalUrl || '';
                const selectedLoginNames = selected
                    .map(cb => cb.dataset.loginName)
                    .filter(Boolean);
                const selectedLoginPassword = selected
                    .map(cb => cb.dataset.loginPassword)
                    .filter(Boolean);
                const body =
                    `Dear Insurance Company,\n\n` +
                    `Please find attached the IAR quotation slip for your review.\n\n` +
                    `Quote Number: ${uniqueNumber}\n\n` +
                    `Insurance Company Portal: ${portalUrl || 'Please contact Arron Insurance Brokers for the portal link.'}\n` +
                    `Login ID(s): ${selectedLoginNames.length ? selectedLoginNames.join(', ') : 'Please contact Arron Insurance Brokers.'}\n` +
                    `Login Password(s): ${selectedLoginPassword.length ? selectedLoginPassword.join(', ') : 'Please contact Arron Insurance Brokers.'}\n\n` +

                    `Please log in to the portal to review the RFQ.\n\n` +
                    `Regards,\nAdani Insurance `;

                const graphResponse = await fetch(
                    'https://graph.microsoft.com/v1.0/me/sendMail',
                    {
                        method: 'POST',
                        headers: {
                            Authorization: `Bearer ${tokenResult.accessToken}`,
                            'Content-Type': 'application/json'
                        },
                        body: JSON.stringify({
                            message: {
                                subject,
                                body: {
                                    contentType: 'Text',
                                    content: body
                                },
                                toRecipients: recipientEmails.map(address => ({
                                    emailAddress: { address }
                                })),
                                attachments
                            },
                            saveToSentItems: true
                        })
                    }
                );

                if (!graphResponse.ok) {
                    const detail = await graphResponse.text();
                    throw new Error(
                        `Microsoft Graph sendMail failed (${graphResponse.status}): ${detail.substring(0, 700)}`
                    );
                }

                const assignmentResponse = await apiFetch(
                    '/api/insurance-company-rfq/assign',
                    {
                        method: 'POST',
                        headers: {
                            'Content-Type': 'application/json'
                        },
                        body: JSON.stringify({
                            quoteId,
                            quotationId,
                            companyId,
                            productCode: 'IAR',
                            recipientLoginIds
                        })
                    }
                );

                const assignmentResult = await assignmentResponse.json().catch(() => ({}));

                if (!assignmentResponse.ok) {
                    throw new Error(
                        'Email sent, but assignment saving failed: ' +
                        (assignmentResult.message || assignmentResponse.status)
                    );
                }

                const successText =
                    'IAR RFQ email sent and assignment saved successfully.';

                setStatus(successText);

                if (window.Swal) {
                    await window.Swal.fire({
                        icon: 'success',
                        title: 'RFQ Sent Successfully',
                        text: successText,
                        confirmButtonColor: '#2a6ab1'
                    });
                } else {
                    alert(successText);
                }

                closePopup();

            } catch (error) {
                console.error('IAR Send RFQ error:', error);
                setStatus(error.message || 'Unable to send IAR RFQ.');
                alert(error.message || 'Unable to send IAR RFQ.');

            } finally {
                sendButton.disabled = false;
                sendButton.textContent = 'Send RFQ →';
            }
        }

        sendRfqBtn?.addEventListener('click', sendRfqToInsuranceCompany);

        // sendRfqBtn?.addEventListener('click', async function () {
        //     const companyId = Number(
        //         document.getElementById('insuranceCompanySelect')?.value || 0
        //     );

        //     const selectedRecipients = Array.from(
        //         document.querySelectorAll(
        //             '#insuranceCompanyRecipients .insurance-company-recipient:checked'
        //         )
        //     );

        //     const status = document.getElementById('insuranceCompanyMessage');

        //     const setStatus = (message) => {
        //         if (status) status.textContent = message;
        //     };

        //     if (!companyId) {
        //         alert('Please select an insurance company.');
        //         return;
        //     }

        //     if (!selectedRecipients.length) {
        //         alert('Please select at least one recipient.');
        //         return;
        //     }

        //     if (!quoteId || !quotationId) {
        //         alert('Quote ID or Quotation ID is missing.');
        //         return;
        //     }

        //     if (!loginId || Number(loginId) <= 0) {
        //         alert('Login session is invalid. Please login again.');
        //         return;
        //     }

        //     const recipientLoginIds = selectedRecipients.map(cb =>
        //         Number(cb.value)
        //     );

        //     const recipientEmails = selectedRecipients.map(cb =>
        //         String(cb.dataset.email || '').trim()
        //     );

        //     if (
        //         recipientLoginIds.some(id => !Number.isInteger(id) || id <= 0) ||
        //         recipientEmails.some(email =>
        //             !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)
        //         )
        //     ) {
        //         alert('One or more selected recipients have an invalid email or Login ID.');
        //         return;
        //     }

        //     sendRfqBtn.disabled = true;
        //     sendRfqBtn.textContent = 'Sending RFQ...';

        //     try {
        //         // 1. Get existing Microsoft 365 session.
        //         if (!window.msalReady || !window.msalInstance) {
        //             throw new Error(
        //                 'Microsoft 365 authentication is not initialized. Please connect Microsoft 365 first.'
        //             );
        //         }

        //         const msal = await window.msalReady;

        //         let account = msal.getActiveAccount();

        //         if (!account) {
        //             const accounts = msal.getAllAccounts();
        //             account = accounts.length ? accounts[0] : null;
        //         }

        //         if (!account) {
        //             throw new Error(
        //                 'Microsoft 365 account not found. Please connect Microsoft 365 first.'
        //             );
        //         }

        //         let tokenResult;

        //         try {
        //             tokenResult = await msal.acquireTokenSilent({
        //                 account,
        //                 scopes: ['User.Read', 'Mail.Send']
        //             });
        //         } catch (tokenError) {
        //             console.error('IAR RFQ token error:', tokenError);

        //             const result = await msal.acquireTokenPopup({
        //                 account,
        //                 scopes: ['User.Read', 'Mail.Send']
        //             });

        //             tokenResult = result;
        //         }

        //         if (!tokenResult?.accessToken) {
        //             throw new Error('Unable to obtain Microsoft Graph access token.');
        //         }

        //         const graphHeaders = {
        //             Authorization: `Bearer ${tokenResult.accessToken}`,
        //             'Content-Type': 'application/json'
        //         };

        //         // 2. Download IAR Excel and PDF using existing JWT APIs.
        //         async function getAttachment(elementId, fileName, contentType) {
        //             const link = document.getElementById(elementId);

        //             if (!link?.href) {
        //                 throw new Error(`${fileName} export link not found.`);
        //             }

        //             const response = await apiFetch(link.href, {
        //                 method: 'GET',
        //                 credentials: 'same-origin',
        //                 cache: 'no-store'
        //             });

        //             if (!response.ok) {
        //                 throw new Error(
        //                     `${fileName} download failed (${response.status}).`
        //                 );
        //             }

        //             const blob = await response.blob();

        //             if (!blob.size) {
        //                 throw new Error(`${fileName} is empty.`);
        //             }

        //             return {
        //                 name: fileName,
        //                 contentType,
        //                 blob
        //             };
        //         }

        //         const files = [];

        //         files.push(
        //             await getAttachment(
        //                 'excelLink',
        //                 `IAR_GenerateSlip_${quoteId}.xlsx`,
        //                 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
        //             )
        //         );

        //         files.push(
        //             await getAttachment(
        //                 'pdfLink',
        //                 `IAR_GenerateSlip_${quoteId}_${quotationId}.pdf`,
        //                 'application/pdf'
        //             )
        //         );

        //         const totalBytes = files.reduce(
        //             (total, file) => total + file.blob.size,
        //             0
        //         );

        //         if (totalBytes > 2.5 * 1024 * 1024) {
        //             throw new Error(
        //                 'PDF and Excel attachments exceed 2.5 MB. Please reduce the file size.'
        //             );
        //         }

        //         // 3. Convert attachments to Base64.
        //         function blobToBase64(blob) {
        //             return new Promise((resolve, reject) => {
        //                 const reader = new FileReader();

        //                 reader.onload = () => {
        //                     const result = reader.result;
        //                     resolve(result.substring(result.indexOf(',') + 1));
        //                 };

        //                 reader.onerror = () => {
        //                     reject(new Error('Unable to read attachment.'));
        //                 };

        //                 reader.readAsDataURL(blob);
        //             });
        //         }

        //         const attachments = [];

        //         for (const file of files) {
        //             attachments.push({
        //                 '@odata.type': '#microsoft.graph.fileAttachment',
        //                 name: file.name,
        //                 contentType: file.contentType,
        //                 contentBytes: await blobToBase64(file.blob)
        //             });
        //         }

        //         // 4. Prepare RFQ email.
        //         const uniqueNumber =
        //             document.querySelector('.rfq span')?.textContent?.trim() || quoteId;

        //         const subject = `Industrial All Risk (IAR) - RFQ - ${uniqueNumber}`;

        //         const body =
        //             'Dear Sir/Madam,\n\n' +
        //             'Please find attached the IAR quotation details in PDF and Excel format.\n\n' +
        //             'Kindly review the details and share your quotation.\n\n' +
        //             'Regards,\n' +
        //             'Arron Insurance Brokers Private Limited';

        //         // 5. Send separate email to each selected recipient.
        //         // This keeps recipient email addresses private.
        //         for (const email of recipientEmails) {
        //             const graphResponse = await fetch(
        //                 'https://graph.microsoft.com/v1.0/me/sendMail',
        //                 {
        //                     method: 'POST',
        //                     headers: graphHeaders,
        //                     body: JSON.stringify({
        //                         message: {
        //                             subject,
        //                             body: {
        //                                 contentType: 'Text',
        //                                 content: body
        //                             },
        //                             toRecipients: [
        //                                 {
        //                                     emailAddress: {
        //                                         address: email
        //                                     }
        //                                 }
        //                             ],
        //                             attachments
        //                         },
        //                         saveToSentItems: true
        //                     })
        //                 }
        //             );

        //             if (!graphResponse.ok) {
        //                 const details = (
        //                     await graphResponse.text().catch(() => '')
        //                 ).substring(0, 500);

        //                 throw new Error(
        //                     `Email sending failed for ${email} (${graphResponse.status}): ${details}`
        //                 );
        //             }
        //         }

        //         // 6. Save RFQ assignment after successful email sending.
        //         const assignmentPayload = {
        //             quoteId: quoteId,
        //             quotationId: quotationId,
        //             companyId: companyId,
        //             productCode: 'IAR',
        //             recipientLoginIds: recipientLoginIds
        //         };

        //         const assignmentResponse = await apiFetch(
        //             '/api/insurance-company-rfq/assign',
        //             {
        //                 method: 'POST',
        //                 headers: {
        //                     'Content-Type': 'application/json'
        //                 },
        //                 body: JSON.stringify(assignmentPayload)
        //             }
        //         );

        //         const assignmentResult = await assignmentResponse.json().catch(() => ({}));

        //         if (!assignmentResponse.ok) {
        //             throw new Error(
        //                 assignmentResult.message ||
        //                 `Email sent, but RFQ assignment failed (${assignmentResponse.status}).`
        //             );
        //         }

        //         // 7. Success.
        //         setStatus('RFQ email sent and assignment saved successfully.');

        //         if (window.Swal && typeof window.Swal.fire === 'function') {
        //             await window.Swal.fire({
        //                 icon: 'success',
        //                 title: 'RFQ Sent Successfully',
        //                 text: `IAR RFQ email sent to ${recipientEmails.length} recipient(s).`,
        //                 confirmButtonColor: '#2a6ab1'
        //             });
        //         } else {
        //             alert(
        //                 `IAR RFQ email sent successfully to ${recipientEmails.length} recipient(s).`
        //             );
        //         }

        //         // Close popup after successful completion.
        //         closePopup();

        //     } catch (error) {
        //         console.error('IAR Send RFQ error:', error);

        //         setStatus(error.message || 'Unable to send IAR RFQ.');

        //         alert(error.message || 'Unable to send IAR RFQ.');

        //     } finally {
        //         sendRfqBtn.disabled = false;
        //         sendRfqBtn.textContent = 'Send RFQ →';
        //     }
        // });


        selectAllBtn?.addEventListener('click', function () {
            const checkboxes = document.querySelectorAll(
                '#insuranceCompanyRecipients .insurance-company-recipient'
            );

            if (!checkboxes.length) {
                return;
            }

            const allChecked = Array.from(checkboxes).every(cb => cb.checked);

            checkboxes.forEach(cb => {
                cb.checked = !allChecked;
            });

            selectAllBtn.textContent = allChecked ? 'Select All' : 'Deselect All';
        });

        openBtn.addEventListener('click', openPopup);
        closeBtn?.addEventListener('click', closePopup);
        cancelBtn?.addEventListener('click', closePopup);
    //     overlay.addEventListener('click', closePopup);
        overlay.addEventListener('click', function (e) {
            if (e.target === overlay) {
                closePopup();
            }
        });
    }

    initInsuranceCompanyPopup();


    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initMail, { once: true });
    } else {
        initMail();
    } //setLink

    load();
})();
