(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const params = new URLSearchParams(window.location.search);
    let marineUploadedDocuments = [];
    const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
    const emailSearchStates = new Map();
    const emailRecipientCache = new Map();
    // Tracks To recipients selected through a named group for group-wise privacy.
    const selectedRecipientGroups = new Map();
    let marineQuoteNumber = '';

    document.addEventListener('DOMContentLoaded', initialize);

    function initialize() {
        if (!loginId) {
            window.location.replace('/AdminLogin.html');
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

        const quoteId = params.get('quoteId') || params.get('quoteid') || '';
        const quotationId = params.get('quotationId') || '';
        const productId = params.get('productId') || params.get('Info') || '0';
        if (!/^\d+$/.test(quoteId) || Number(quoteId) <= 0 ||
            !/^\d+$/.test(quotationId) || Number(quotationId) <= 0) {
            showNotice('A valid Marine quote and quotation reference is required.');
            return;
        }

        const backQuery = new URLSearchParams();
        if (productId)
            backQuery.set('Info', productId);
        if (quotationId)
            backQuery.set('quotationId', quotationId);
        if (quoteId)
            backQuery.set('quoteid', quoteId);
        const backQueryString = backQuery.toString();
        $('backToQuote').href =
            `/Marine/premium-calc.html${backQueryString ? `?${backQueryString}` : ''}`;
        document.title = `${getProductName(productId)} - Generate Slip`;
        document.querySelector('.slip-heading h1').textContent = 'GENERATE SLIP';
        document.querySelector('.slip-heading span').textContent =
            getProductName(productId);

        bindAccordions();
        bindActions(quoteId, quotationId);
        void loadQuotationAndRecordSlip(quoteId, quotationId);
    }

    async function loadQuotationAndRecordSlip(quoteId, quotationId) {
        setPageProgress(true, 'Loading...');
        try {
            showNotice('Loading Marine quotation slip...');
            const quotationPromise = request(
                `/api/marine/view-marine-quotation/${encodeURIComponent(quoteId)}` +
                `?quotationId=${encodeURIComponent(quotationId)}`);
            const clausePromise = request('/api/marine/lookups/clauses?type=Clause');
            const details = await quotationPromise;
            const policyStartDate = getValue(details.details, 'Marine_policy_period');
            const policyDate = toPolicyDate(policyStartDate);
            const insurerLookupUrl = policyDate
                ? `/api/marine/lookups/insurance-companies?policyStartDate=${encodeURIComponent(policyDate)}`
                : '/api/marine/lookups/insurance-companies';
            const [clauses, insurers] = await Promise.all([
                clausePromise,
                request(insurerLookupUrl)
            ]);
            renderSlip(details, clauses, insurers);
            $('slipActions').hidden = false;
            $('slipNotice').hidden = true;
            setPageProgress(false);
            void recordGeneratedStatus(details, quoteId, quotationId);
        } catch (error) {
            showNotice(`Unable to load the Marine slip: ${error.message}`);
        } finally {
            setPageProgress(false);
        }
    }

    async function recordGeneratedStatus(details, quoteId, quotationId) {
        const generatedStatus = getValue(details.details, 'Generate_Slip_Status');
        if (String(generatedStatus ?? '').trim().toLocaleLowerCase() === 'yes')
            return;

        try {
            await request(
                `/api/marine/slips/${encodeURIComponent(quoteId)}/mark-generated` +
                `?quotationId=${encodeURIComponent(quotationId)}`,
                { method: 'POST' });
        } catch (error) {
            showNotice(`Slip loaded, but its generated status could not be recorded: ${error.message}`);
        }
    }

    function renderSlip(quotation, clauses, insurers) {
        const header = quotation.header || {};
        const details = quotation.details || {};
        marineQuoteNumber = String(getValue(header, 'Marine_QuoteNumber') || '').trim();
        const quoteFileIdentifier = marineQuoteNumber || String(quotation.quoteId || '');
        $('excelAttachmentName').textContent =
            `Marine_GenerateSlip_${quoteFileIdentifier}.xlsx`;
        $('pdfAttachmentName').textContent =
            `Marine_GenerateSlip_${quoteFileIdentifier}.pdf`;
        const insurerId = getValue(details, 'Marine_InsuranceCompany');
        const insurer = insurers.find(item => Number(getValue(item, 'id', 'Id')) === Number(insurerId));
        const startDate = getValue(details, 'Marine_policy_period');
        const endDate = getValue(details, 'Marine_policy_period_too');
        const insuredName = getValue(header, 'Marine_InsuredName') || '-';
        const policyType = getValue(details, 'Marine_Type_of_policy');
        const companyNames = [...new Set((quotation.locations || [])
            .map(location => getValue(location, 'Marine_Company_Name'))
            .filter(Boolean))];
        const subjectName = companyNames.length
            ? companyNames.length === 1
                ? companyNames[0]
                : `${companyNames.slice(0, -1).join(', ')} & ${companyNames.at(-1)}`
            : insuredName;
        // $('mailSubject').value = `Request for Quotation - Marine Insurance Programme` +
        //     (subjectName ? ` for ${subjectName}` : '');
        const baseMailSubject = 'Request for Quotation - Marine Insurance Programme' +
            (subjectName ? ` for ${subjectName}` : '');

        const subjectUniqueNumber = String(marineQuoteNumber || '').trim();

        $('mailSubject').value =
            subjectUniqueNumber &&
                !baseMailSubject.toLowerCase().includes(subjectUniqueNumber.toLowerCase())
                ? `${baseMailSubject} - Quote No: ${subjectUniqueNumber}`
                : baseMailSubject;

        const rfqRows = [
            ['Quote Number', getValue(header, 'Marine_QuoteNumber')],
            ['Insured Name', insuredName],
            ['Address', getValue(header, 'Marine_Address')],
            ['Additional Insured', formatAdditionalInsured(getValue(details, 'Additional_Insured'))],
            ['Email ID', getValue(header, 'Marine_EmailID')],
            ['Insurance Company', getValue(insurer, 'name', 'Name')],
            ['Policy Period', formatPolicyPeriod(startDate, endDate)],
            ['Type of Policy', policyType]
        ];
        if (policyType?.toLowerCase() === 'sales turn over policy' &&
            getValue(details, 'Marine_STOPApply')) {
            rfqRows.push(['STOP Applicability', getValue(details, 'Marine_STOPApply')]);
        }
        rfqRows.push(
            ['Sum Insured', formatMoney(getValue(details, 'Marine_Total_Sum_Insured', 'Marine_Amount'))],
            ['Premium Payable', formatMoney(getValue(details, 'Marine_Premium_Payable'))]
        );
        renderDetailRows('rfqContent', rfqRows);

        const proposalRows = [
            ['Subject Matters', getValue(details, 'Marine_Description_of_Commodity')],
            ['Conveyance', joinTextAndOther(
                getValue(details, 'Marine_Conveyance'),
                getValue(details, 'Marine_Conveyance_Other'))]
        ];
        if (isTrue(getValue(details, 'Chk_Purchase')))
            proposalRows.push(['Inland (Purchase)', getValue(details, 'Domestic_Purchase')]);
        proposalRows.push(
            ['Exports', getValue(details, 'Exports')],
            ['Imports', getValue(details, 'Imports')]
        );
        if (isTrue(getValue(details, 'Chk_Cif')))
            proposalRows.push(['CIF Import', getValue(details, 'CIF_Import')]);
        proposalRows.push(
            ['Stock Transfer', getValue(details, 'Stock_Transfer')],
            ['Carrier', getValue(details, 'Carrier_Info')],
            ['Packing', joinTextAndOther(
                getValue(details, 'Marine_Details_of_Packing'),
                getValue(details, 'Marine_Details_of_Paking_Other'))]
        );
        renderDetailRows('proposalContent', proposalRows);
        const deductible = getFirstNonEmptyValue(
            details,
            'Excess',
            'Marine_Duty1',
            'Marine_Duty') ??
            getFirstNonEmptyValue(header, 'Marine_Duty');
        const deductibleContent = $('deductiblesContent');
        deductibleContent.replaceChildren();
        const deductibleValue = document.createElement('div');
        deductibleValue.className = 'deductible-value';
        deductibleValue.textContent = deductible || 'No deductible recorded for this quotation.';
        deductibleContent.appendChild(deductibleValue);
        renderNotes(getValue(header, 'Marine_Notes'));
        renderLocations(quotation.locations || []);
        renderClaims(quotation.claims || []);
        renderClauses(details, clauses || []);
        renderRequirements(quotation.specialConditions || []);
        renderConditions(
            quotation.specialConditions || [],
            quotation.freeformSpecialConditions || []);
        expandVisibleSections();
    }

    function expandVisibleSections() {
        document.querySelectorAll('.slip-section:not([hidden])').forEach(section => {
            const button = section.querySelector('.section-head');
            const content = $(button.getAttribute('aria-controls'));
            button.setAttribute('aria-expanded', 'true');
            section.classList.remove('collapsed');
            content.hidden = false;
            button.querySelector('.section-arrow').innerHTML = '&#8963;';
        });
    }

    function renderDetailRows(containerId, entries) {
        const root = $(containerId);
        root.replaceChildren();
        entries.filter(([, value]) => value !== null && value !== undefined && String(value).trim() !== '')
            .forEach(([label, value], index) => {
                const row = document.createElement('div');
                row.className = 'detail-row';
                const number = document.createElement('b');
                number.textContent = String(index + 1);
                const heading = document.createElement('strong');
                heading.textContent = label;
                const content = document.createElement('span');
                content.textContent = String(value);
                row.append(number, heading, content);
                root.appendChild(row);
            });
    }

    function renderNotes(notes) {
        const section = $('notesSection');
        const root = $('notesContent');
        root.replaceChildren();
        section.hidden = !notes || !String(notes).trim();
        if (!section.hidden) {
            const content = document.createElement('p');
            content.className = 'notes-content';
            content.textContent = String(notes);
            root.appendChild(content);
        }
    }

    function renderLocations(locations) {
        const body = $('annexContent').querySelector('tbody');
        const footer = $('annexContent').querySelector('tfoot tr');
        body.replaceChildren();
        const totals = [0, 0, 0, 0, 0];
        locations.forEach((location, index) => {
            const amounts = [
                Number(getValue(location, 'Marine_Import')) || 0,
                Number(getValue(location, 'Marine_Domestic')) || 0,
                Number(getValue(location, 'Marine_Exports_sales')) || 0,
                Number(getValue(location, 'Marine_Domestic_sales')) || 0
            ];
            amounts.push(amounts.reduce((sum, amount) => sum + amount, 0));
            amounts.forEach((amount, amountIndex) => totals[amountIndex] += amount);
            const row = document.createElement('tr');
            [
                index + 1,
                getValue(location, 'Marine_Company_Name') || '-',
                getValue(location, 'Marine_Insured_Name') || '-',
                getValue(location, 'Address') || '-',
                ...amounts.map(formatMoney)
            ].forEach(value => {
                const cell = document.createElement('td');
                cell.textContent = String(value);
                row.appendChild(cell);
            });
            body.appendChild(row);
        });
        if (!locations.length) {
            const row = document.createElement('tr');
            const cell = document.createElement('td');
            cell.colSpan = 9;
            cell.className = 'empty-row';
            cell.textContent = 'No insured locations are recorded for this quotation.';
            row.appendChild(cell);
            body.appendChild(row);
        }
        footer.replaceChildren();
        const label = document.createElement('td');
        label.colSpan = 4;
        label.textContent = 'TOTAL';
        footer.appendChild(label);
        totals.forEach(total => {
            const cell = document.createElement('td');
            cell.textContent = formatMoney(total);
            footer.appendChild(cell);
        });
    }

    function renderClaims(claims) {
        const cards = document.querySelector('.claim-cards');
        cards.replaceChildren();
        $('claimSection').hidden = !claims.length;
        const groups = new Map();
        claims.forEach(claim => {
            const company = String(getValue(claim, 'Company_Name') || 'Unknown company');
            if (!groups.has(company))
                groups.set(company, []);
            groups.get(company).push(claim);
        });
        [...groups.entries()].sort(([left], [right]) => left.localeCompare(right))
            .forEach(([company, rows]) => {
            const premium = rows.reduce(
                (total, claim) => total + (Number(getValue(claim, 'Premium_paid_till')) || 0), 0);
            const incurred = rows.reduce(
                (total, claim) => total + (Number(getValue(claim, 'Incurred_Claims')) || 0), 0);
            const cardRows = [...rows]
                .sort((left, right) =>
                    String(getValue(left, 'Year') || '').localeCompare(String(getValue(right, 'Year') || '')))
                .map(claim => ({
                Year: getValue(claim, 'Year'),
                Premium: Number(getValue(claim, 'Premium_paid_till')) || 0,
                Incurred: Number(getValue(claim, 'Incurred_Claims')) || 0
            }));
            cardRows.push({ Year: 'TOTAL', Premium: premium, Incurred: incurred, IsTotal: true });
            cards.appendChild(createClaimCard(company || '-', cardRows));
        });
        if (claims.length) {
            const byYear = new Map();
            claims.forEach(claim => {
                const year = String(getValue(claim, 'Year') || '');
                const row = byYear.get(year) || {
                    Year: year,
                    Premium_paid_till: 0,
                    Incurred_Claims: 0
                };
                row.Premium_paid_till += Number(getValue(claim, 'Premium_paid_till')) || 0;
                row.Incurred_Claims += Number(getValue(claim, 'Incurred_Claims')) || 0;
                row.Claim_experience = row.Premium_paid_till
                    ? row.Incurred_Claims / row.Premium_paid_till * 100
                    : 0;
                byYear.set(year, row);
            });
            const totalPremium = claims.reduce(
                (total, claim) => total + (Number(getValue(claim, 'Premium_paid_till')) || 0), 0);
            const totalIncurred = claims.reduce(
                (total, claim) => total + (Number(getValue(claim, 'Incurred_Claims')) || 0), 0);
            const consolidated = [...byYear.values()]
                .sort((left, right) => left.Year.localeCompare(right.Year))
                .map(row => ({
                Year: row.Year,
                Premium: row.Premium_paid_till,
                Incurred: row.Incurred_Claims
            }));
            consolidated.push({
                Year: 'TOTAL',
                Premium: totalPremium,
                Incurred: totalIncurred,
                IsTotal: true
            });
            cards.appendChild(createClaimCard('TOTAL (Consolidated)', consolidated));
        }
    }

    function createClaimCard(title, claims) {
        const card = document.createElement('div');
        card.className = 'claim-card';
        const heading = document.createElement('div');
        heading.className = 'claim-card-title';
        heading.textContent = title;
        card.appendChild(heading);
        const table = document.createElement('table');
        table.className = 'claim-table';
        const header = document.createElement('thead');
        const headerRow = document.createElement('tr');
        [
            ['Year'],
            ['Premium', 'Paid', 'Till (₹)'],
            ['Incurred', 'Claims (₹)'],
            ['Claim', 'Experience']
        ].forEach(lines => {
            const cell = document.createElement('th');
            cell.append(...lines.flatMap((line, index) =>
                index ? [document.createElement('br'), document.createTextNode(line)] : [document.createTextNode(line)]));
            headerRow.appendChild(cell);
        });
        header.appendChild(headerRow);
        table.appendChild(header);
        const body = document.createElement('tbody');
        claims.forEach(claim => {
            const row = document.createElement('tr');
            const premium = Number(getValue(claim, 'Premium', 'Premium_paid_till')) || 0;
            const incurred = Number(getValue(claim, 'Incurred', 'Incurred_Claims')) || 0;
            const ratio = premium > 0 ? incurred / premium * 100 : 0;
            const isTotal = getValue(claim, 'IsTotal') === true;
            if (isTotal)
                row.classList.add('claim-total');
            [
                getValue(claim, 'Year') || '-',
                formatMoney(premium),
                formatMoney(incurred),
                !isTotal && premium === 0 ? '0%' : `${ratio.toFixed(2)}%`
            ].forEach(value => {
                const cell = document.createElement('td');
                cell.textContent = String(value);
                row.appendChild(cell);
            });
            body.appendChild(row);
        });
        table.appendChild(body);
        card.appendChild(table);
        return card;
    }

    function renderClauses(details, clauses) {
        const root = $('clausesContent').querySelector('.clause-grid');
        root.replaceChildren();
        const selectedIds = String(getValue(details, 'Marine_Clauses') || '')
            .split(',').map(value => value.trim()).filter(Boolean);
        const selected = clauses.filter(clause =>
            selectedIds.includes(String(getValue(clause, 'id', 'Id'))));
        $('clausesSection').hidden = !selected.length;
        if (!selected.length) {
            const empty = document.createElement('p');
            empty.className = 'empty-row';
            empty.textContent = 'No clauses are selected for this quotation.';
            root.appendChild(empty);
            return;
        }
        selected.forEach(clause => {
            const item = document.createElement('div');
            item.className = 'clause-item';
            item.textContent = getValue(clause, 'itemText', 'ItemText') || '';
            root.appendChild(item);
        });
    }

    function renderRequirements(conditions) {
        const root = $('requirementsContent');
        root.querySelectorAll('.marine-requirement').forEach(row => row.remove());
        root.querySelectorAll('.empty-row').forEach(row => row.remove());
        const heading = root.querySelector('.requirements-heading');
        if (heading)
            heading.hidden = !conditions.some(condition => getValue(condition, 'Condition'));
        const selected = conditions
            .filter(condition => getValue(condition, 'Condition'))
            .map(condition => ({
                requirement: getValue(condition, 'Condition'),
                condition: getValue(condition, 'Special_Requirements') || '-'
            }));
        if (!selected.length) {
            $('requirementsSection').hidden = true;
            const empty = document.createElement('p');
            empty.className = 'empty-row marine-requirement';
            empty.textContent = 'No special requirements are selected.';
            root.appendChild(empty);
            return;
        }
        selected.forEach(({ requirement, condition }) => {
            const line = document.createElement('div');
            line.className = 'marine-requirement special-condition special-req-row';
            const name = document.createElement('span');
            name.className = 'special-req-text';
            name.textContent = requirement;
            const detail = document.createElement('span');
            detail.className = 'special-req-value';
            detail.textContent = condition;
            line.append(name, detail);
            root.appendChild(line);
        });
    }

    function renderConditions(conditions, freeformConditions) {
        const root = $('conditionsContent');
        root.querySelectorAll('.condition-item').forEach(item => item.remove());
        const checklistCustom = conditions.filter(condition =>
            Number(getValue(condition, 'Policy_Type')) === 0)
            .map(condition => getValue(condition, 'Condition', 'Special_Requirements'))
            .filter(Boolean);
        const freeform = freeformConditions.map(condition => {
            const name = getValue(condition, 'condition');
            const value = getValue(condition, 'value');
            return value ? `${name}: ${value}` : name;
        }).filter(Boolean);
        const custom = [...checklistCustom, ...freeform];
        $('conditionsSection').hidden = !custom.length;
        (custom.length ? custom : ['No special conditions are recorded.']).forEach(text => {
            const item = document.createElement('p');
            item.className = `condition-item${custom.length ? '' : ' empty-row'}`;
            item.textContent = String(text);
            root.appendChild(item);
        });
    }

    function getValue(record, ...keys) {
        if (!record || typeof record !== 'object') return null;
        for (const candidate of keys) {
            const key = Object.keys(record).find(name =>
                name.toLowerCase() === candidate.toLowerCase());
            if (key && record[key] !== null && record[key] !== undefined)
                return record[key];
        }
        return null;
    }

    function getFirstNonEmptyValue(record, ...keys) {
        for (const key of keys) {
            const value = getValue(record, key);
            if (value !== null && value !== undefined && String(value).trim() !== '')
                return value;
        }
        return null;
    }

    function formatMoney(value) {
        const amount = Number(value);
        return Number.isFinite(amount)
            ? new Intl.NumberFormat('en-IN', { maximumFractionDigits: 0 }).format(amount)
            : '-';
    }

    function formatDate(value) {
        if (!value) return '-';
        const date = new Date(value);
        return Number.isNaN(date.getTime())
            ? String(value)
            : new Intl.DateTimeFormat('en-IN', {
                day: '2-digit',
                month: 'short',
                year: 'numeric'
            }).format(date);
    }

    function formatPolicyPeriod(start, end) {
        if (!start) return '';
        const first = formatDate(start);
        const sentinel = new Date(end);
        if (!end || (!Number.isNaN(sentinel.getTime()) && sentinel <= new Date('1800-01-01')))
            return `${first} to Till the end of transit`;
        return `${first} to ${formatDate(end)} (Both Days Inclusive)`;
    }

    function toPolicyDate(value) {
        if (!value) return '';
        const text = String(value);
        if (/^\d{4}-\d{2}-\d{2}/.test(text))
            return text.slice(0, 10);
        const date = new Date(text);
        return Number.isNaN(date.getTime())
            ? ''
            : `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
    }

    function joinTextAndOther(text, other) {
        if (!text) return other || '';
        if (!other) return text;
        return `${text} - ${other}`;
    }

    function formatAdditionalInsured(value) {
        if (!value) return '';
        return String(value).split('|').map(name => name.trim()).filter(Boolean).join(', ');
    }

    function isTrue(value) {
        return value === true || String(value).toLowerCase() === 'true' || value === 1 || value === '1';
    }

    function getProductName(id) {
        const names = {
            15: 'Marine Inland Open Policy',
            16: 'Marine Export Open Policy',
            17: 'Marine Import Open Policy',
            18: 'Marine Inland Specific Policy',
            19: 'Marine Export Specific Policy',
            20: 'Marine Import Specific Policy',
            21: 'Marine Sales Turn Over Policy (STOP) Policy'
        };
        return names[Number(id)] || 'Marine';
    }

function getJwtToken() {
    return sessionStorage.getItem('authToken') ||
        localStorage.getItem('authToken') ||
        '';
}

async function request(url, options = {}) {
    const token = getJwtToken();

    if (!token) {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        window.location.replace('/AdminLogin.html');
        throw new Error('Login token is missing. Please log in again.');
    }

    const response = await fetch(url, {
        ...options,
        headers: {
            ...(options.headers || {}),
            'Authorization': `Bearer ${ token }`,
            'X-Login-Id': loginId
        }
    });

    if (response.status === 401) {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        window.location.replace('/AdminLogin.html');
        throw new Error('Your session has expired. Please log in again.');
    }

    const body = await response.json().catch(() => null);

    if (!response.ok) {
        throw new Error(
            body?.message ||
            body?.title ||
            `Request failed(${ response.status }).`
        );
    }

    return body;
}

    // async function request(url, options = {}) {
    //     const response = await fetch(url, {
    //         ...options,
    //         headers: {
    //             ...options.headers,
    //             'X-Login-Id': loginId
    //         }
    //     });
    //     const body = await response.json().catch(() => null);
    //     if (!response.ok) {
    //         throw new Error(body?.message || body?.title || `Request failed (${response.status}).`);
    //     }
    //     return body;
    // }

    function bindAccordions() {
        document.querySelectorAll('.section-head').forEach(button => {
            button.addEventListener('click', () => {
                const section = button.closest('.slip-section');
                const content = $(button.getAttribute('aria-controls'));
                const expanded = button.getAttribute('aria-expanded') === 'true';
                button.setAttribute('aria-expanded', String(!expanded));
                section.classList.toggle('collapsed', expanded);
                content.hidden = expanded;
                button.querySelector('.section-arrow').innerHTML = expanded ? '&#8964;' : '&#8963;';
            });
        });
    }


    function ensureConnectMicrosoft365Button() {
        const footer = document.querySelector('.mail-footer');
        const sendButton = $('sendMailButton');
        if (!footer || !sendButton) return;

        let button = $('connectMicrosoft365Button');

        if (!button) {
            button = document.createElement('button');
            button.type = 'button';
            button.id = 'connectMicrosoft365Button';
            button.className = 'send-mail-button';
            button.textContent = 'Connect Microsoft 365';
            footer.insertBefore(button, sendButton);
        }

        if (button.dataset.microsoft365Bound !== 'true') {
            button.addEventListener('click', connectMarineMicrosoft365);
            button.dataset.microsoft365Bound = 'true';
        }
    }

    async function resolveMarineMsalInstance() {
        if (!window.msal?.PublicClientApplication) {
            throw new Error(
                'MSAL Browser library is not loaded. Check the MSAL script in Marine HTML.'
            );
        }

        const config = window.OutlookGraphConfig;

        if (!config?.clientId || !config?.tenantId) {
            throw new Error(
                'Microsoft configuration is missing. Check /js/outlook-graph-config.js.'
            );
        }

        if (window.msalInstance &&
            typeof window.msalInstance.getAllAccounts === 'function') {
            return window.msalInstance;
        }

        const instance = new window.msal.PublicClientApplication({
            auth: {
                clientId: config.clientId,
                authority:
                    `https://login.microsoftonline.com/${encodeURIComponent(config.tenantId)}`,
                redirectUri: window.location.origin
            },
            cache: {
                cacheLocation: 'sessionStorage'
            }
        });

        await instance.initialize();

        window.msalInstance = instance;
        return instance;
    }
    // async function resolveMarineMsalInstance() {
    //     let instance = window.msalInstance || null;

    //     if (window.msalReady) {
    //         try {
    //             const readyInstance = await window.msalReady;
    //             if (readyInstance &&
    //                 typeof readyInstance.getAllAccounts === 'function') {
    //                 instance = readyInstance;
    //             }
    //         } catch (error) {
    //             console.error('Marine MSAL initialization failed:', error);
    //         }
    //     }

    //     if (instance && typeof instance.getAllAccounts === 'function') {
    //         return instance;
    //     }

    //     throw new Error(
    //         'Microsoft authentication is not initialized. ' +
    //         'Please check /js/msal-config.js.'
    //     );
    // }

    async function connectMarineMicrosoft365() {
        const button = $('connectMicrosoft365Button');
        const originalText = button.textContent;

        button.disabled = true;
        button.textContent = 'Connecting...';

        try {
            const msal = await resolveMarineMsalInstance();

            let account = msal.getActiveAccount();
            if (!account) {
                account = msal.getAllAccounts()[0] || null;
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
            } catch {
                tokenResult = await msal.acquireTokenPopup({
                    account,
                    scopes: ['User.Read', 'Mail.Send']
                });
            }

            if (!tokenResult?.accessToken) {
                throw new Error('Unable to obtain Microsoft Graph access token.');
            }

            button.textContent = 'Microsoft 365 Connected';
            if (window.Swal) {
                await Swal.fire({
                    icon: 'success',
                    title: 'Microsoft 365 Connected',
                    text: 'Marine emails can now be sent directly.',
                    confirmButtonColor: '#2a6ab1'
                });
            }
        } catch (error) {
            console.error('Marine Microsoft 365 connection error:', error);
            button.textContent = originalText;

            if (window.Swal) {
                await Swal.fire({
                    icon: 'error',
                    title: 'Connection Failed',
                    text: error.message || 'Unable to connect Microsoft 365.'
                });
            } else {
                alert(error.message || 'Unable to connect Microsoft 365.');
            }
        } finally {
            button.disabled = false;
        }
    }


    function bindActions(quoteId, quotationId) {
        document.querySelectorAll('[data-action^="export-"]').forEach(button => {
            button.addEventListener('click', () => {
                const format = {
                    'export-excel': 'xlsx',
                    'export-word': 'doc',
                    'export-pdf': 'pdf'
                }[button.dataset.action];
                if (format)
                    void downloadExport(button, quoteId, quotationId, format);
            });
        });
        $('printSlip').addEventListener('click', () => window.print());
        const connectButton = $('connectMicrosoft365Button');

        if (connectButton) {
            connectButton.addEventListener('click', connectMarineMicrosoft365);
        }
        $('openMail').addEventListener('click', openMail);
        $('closeMail').addEventListener('click', closeMail);
        $('cancelMail').addEventListener('click', closeMail);
        $('mailOverlay').addEventListener('click', closeMail);
        ['mailTo', 'mailCc'].forEach(id => {
            $(id).addEventListener('input', searchEmailRecipients);
        });
        $('mailForm').addEventListener('submit', event => {
            event.preventDefault();
            void sendMail(quoteId, quotationId);
        });
        $('mailMessage').addEventListener('input', resizeMailMessage);
        resizeMailMessage();
        document.querySelectorAll('[data-remove-attachment]').forEach(button => {
            button.addEventListener('click', () => {
                const type = button.dataset.removeAttachment;
                $(`${type}Attachment`).hidden = true;
            });
        });
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && !$('mailDialog').hidden)
                closeMail();
        });
    }

    function openMail() {
        ensureMarineUploadUi();
        renderMarineUploadDocuments();
        $('excelAttachment').hidden = false;
        $('pdfAttachment').hidden = false;
        $('mailMessageStatus').hidden = true;
        $('mailMessageStatus').textContent = '';
        $('mailMessageStatus').classList.remove('success');
        $('mailDialog').hidden = false;
        $('mailOverlay').hidden = false;
        resizeMailMessage();
        $('mailTo').focus();
    }

    function closeMail() {
        emailSearchStates.forEach(state => {
            window.clearTimeout(state.timer);
            state.controller?.abort();
        });
        emailSearchStates.clear();
        ['mailTo', 'mailCc'].forEach(id => {
            $(`${id}Suggestions`).hidden = true;
            $(id).setAttribute('aria-expanded', 'false');
        });
        $('mailDialog').hidden = true;
        $('mailOverlay').hidden = true;
    }

    function searchEmailRecipients(event) {
        const input = event.currentTarget;
        const list = $(`${input.id}Suggestions`);
        const state = emailSearchStates.get(input.id) || {};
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
                if (error.name !== 'AbortError')
                    renderEmailSuggestionMessage(input, 'Unable to search email recipients.');
            }
        }, 450);
        emailSearchStates.set(input.id, state);
    }

    function renderEmailSuggestions(input, recipients, searchTerm) {
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();

        // Some recipient APIs return one address per row; others return a
        // comma/semicolon-separated list. Expand both formats into individual
        // addresses so selecting a group adds every member to the To/CC input.
        const normalized = [];
        (Array.isArray(recipients) ? recipients : []).forEach(recipient => {
            const rawAddresses = recipient.emailAddress ?? recipient.EmailAddress ??
                recipient.email ?? recipient.Email ?? '';
            const groupName = String(recipient.groupName ?? recipient.GroupName ?? '').trim();
            const displayName = String(recipient.displayName ?? recipient.DisplayName ?? '').trim();
            String(rawAddresses).split(/[;,]/).map(address => address.trim())
                .filter(Boolean).forEach(emailAddress => {
                    if (/^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/.test(emailAddress)) {
                        normalized.push({ emailAddress, groupName, displayName });
                    }
                });
        });

        const groups = new Map();
        normalized.forEach(recipient => {
            const name = recipient.groupName;
            const key = name.toLocaleLowerCase();
            // Do not require the group name itself to contain the search text:
            // the API may have matched a member's name/email instead.
            if (!key) return;
            if (!groups.has(key))
                groups.set(key, { name, addresses: new Map() });
            groups.get(key).addresses.set(
                recipient.emailAddress.toLocaleLowerCase(), recipient.emailAddress);
        });

        groups.forEach(group => addEmailSuggestion(
            input,
            `Group: ${group.name}`,
            `${group.addresses.size} email recipient(s)`,
            () => addSelectedRecipients(input, [...group.addresses.values()], group.name)));

        const uniqueRecipients = new Map();
        normalized.forEach(recipient => {
            const key = recipient.emailAddress.toLocaleLowerCase();
            if (!uniqueRecipients.has(key)) uniqueRecipients.set(key, recipient);
        });
        uniqueRecipients.forEach(recipient => addEmailSuggestion(
            input,
            recipient.displayName
                ? `${recipient.displayName} <${recipient.emailAddress}>`
                : recipient.emailAddress,
            recipient.groupName,
            () => addSelectedRecipients(input, [recipient.emailAddress], null)));

        if (!list.childElementCount)
            renderEmailSuggestionMessage(input, 'No matching email recipients found.');
        else
            showEmailSuggestions(input, list);
    }

    function addEmailSuggestion(input, label, detail, onSelect) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'mail-suggestion';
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
        showEmailSuggestions(input, $(`${input.id}Suggestions`));
    }

    function renderEmailSuggestionMessage(input, message) {
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();
        const text = document.createElement('div');
        text.className = 'mail-suggestion';
        text.textContent = message;
        list.appendChild(text);
        showEmailSuggestions(input, list);
    }

    function showEmailSuggestions(input, list) {
        list.hidden = false;
        input.setAttribute('aria-expanded', 'true');
    }

    function addSelectedRecipients(input, addresses, groupName = null) {
        const value = input.value;
        const separatorIndex = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
        const precedingRecipients = separatorIndex < 0
            ? []
            : value.slice(0, separatorIndex)
                .split(/[;,]/)
                .map(address => address.trim())
                .filter(Boolean);
        const recipients = new Map();

        // Preserve recipients already typed/selected and their existing group mapping.
        precedingRecipients.forEach(address => {
            const normalized = String(address || '').trim();
            if (!normalized) return;
            recipients.set(normalized.toLocaleLowerCase(), normalized);
        });

        // Only the newly selected addresses get the selected group mapping.
        (addresses || []).forEach(address => {
            const normalized = String(address || '').trim();
            if (!normalized) return;
            const key = normalized.toLocaleLowerCase();
            recipients.set(key, normalized);

            if (input.id === 'mailTo') {
                if (groupName) {
                    selectedRecipientGroups.set(key, groupName);
                } else {
                    // A single-recipient suggestion is an individual recipient;
                    // do not alter mappings for recipients already in the input.
                    selectedRecipientGroups.delete(key);
                }
            }
        });
        input.value = recipients.size ? `${[...recipients.values()].join('; ')}; ` : '';
        $(`${input.id}Suggestions`).hidden = true;
        input.setAttribute('aria-expanded', 'false');
        input.focus();
    }

    function showNotice(message, isSuccess = false) {
        $('slipNotice').textContent = message;
        $('slipNotice').classList.toggle('success', isSuccess);
        $('slipNotice').hidden = false;
    }

    function setPageProgress(isVisible, text = 'Loading...') {
        $('pageProgress').hidden = !isVisible;
        $('pageProgressText').textContent = text;
        document.querySelector('.marine-slip-page').setAttribute('aria-busy', String(isVisible));
    }

    async function downloadExport(button, quoteId, quotationId, format) {
        const url = `/api/marine/slips/${encodeURIComponent(quoteId)}/export` +
            `?quotationId=${encodeURIComponent(quotationId)}&format=${encodeURIComponent(format)}`;
        button.disabled = true;
        $('slipNotice').hidden = true;
        try {
            // const response = await fetch(url, { headers: { 'X-Login-Id': loginId } });

            const token = getJwtToken();

            if (!token) {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                return;
            }

            const response = await fetch(url, {
                headers: {
                    'Authorization': `Bearer ${token}`,
                    'X-Login-Id': loginId
                }
            });

            if (response.status === 401) {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                return;
            }

            if (!response.ok) {
                const body = await response.json().catch(() => null);
                throw new Error(body?.message || body?.title || `Export failed (${response.status}).`);
            }

            const blob = await response.blob();
            if (blob.size === 0)
                throw new Error(`The ${format.toUpperCase()} document is empty.`);

            const disposition = response.headers.get('Content-Disposition') || '';
            const fileName = getExportFileName(disposition, quoteId, format);
            const link = document.createElement('a');
            const objectUrl = URL.createObjectURL(blob);
            link.href = objectUrl;
            link.download = fileName;
            document.body.appendChild(link);
            link.click();
            link.remove();
            window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
            const formatName = format === 'xlsx' ? 'Excel workbook' :
                format === 'doc' ? 'Word document' : 'PDF document';
            showNotice(`${formatName} downloaded.`, true);
        } catch (error) {
            showNotice(`Unable to export the Marine slip: ${error.message}`);
        } finally {
            button.disabled = false;
        }
    }

    function getExportFileName(disposition, quoteId, format) {
        const encodedName = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
        const plainName = /filename="?([^";]+)"?/i.exec(disposition)?.[1];
        const fileIdentifier = marineQuoteNumber || String(quoteId);
        const fallbackFileName = `Marine_GenerateSlip_${fileIdentifier}.${format}`;
        if (encodedName) {
            try {
                return decodeURIComponent(encodedName);
            } catch {
                return fallbackFileName;
            }
        }
        return plainName || fallbackFileName;
    }

    function resizeMailMessage() {
        const message = $('mailMessage');
        message.style.height = 'auto';
        message.style.height = `${message.scrollHeight}px`;
    }



    function ensureMarineUploadUi() {
        const pdfAttachment = $('pdfAttachment');
        const anchor = pdfAttachment?.parentElement;
        if (!anchor || $('marineUploadDocuments')) return;

        const wrap = document.createElement('div');
        wrap.id = 'marineUploadDocumentsWrap';
        wrap.style.cssText = 'display:inline-flex;align-items:flex-start;flex-wrap:wrap;gap:8px;width:fit-content;max-width:100%;margin:8px 0;padding:8px;border:1px dashed #b8cce5;border-radius:6px;background:#f8fbff;box-sizing:border-box;';
        const button = document.createElement('button');
        button.type = 'button';
        button.id = 'marineUploadDocuments';
        button.textContent = '+ Browse & Upload Document';
        button.style.cssText = 'display:inline-flex;align-items:center;justify-content:center;min-height:38px;padding:7px 12px;border:1px solid #2867b2;border-radius:5px;background:#fff;color:#2867b2;font-size:12px;font-weight:600;line-height:1.25;white-space:normal;cursor:pointer;';
        const input = document.createElement('input');
        input.type = 'file';
        input.id = 'marineUploadDocumentsInput';
        input.multiple = true;
        input.accept = '.pdf,.xls,.xlsx,.doc,.docx,.jpg,.jpeg,.png,.txt,.csv';
        input.hidden = true;
        const list = document.createElement('div');
        list.id = 'marineUploadDocumentsList';
        list.style.cssText = 'display:flex;flex:1 0 100%;flex-direction:column;gap:5px;width:100%;max-width:100%;margin-top:2px;';
        const help = document.createElement('small');
        help.textContent = 'Select documents to attach with the quotation.';
        help.style.cssText = 'display:inline-block;align-self:center;max-width:110px;color:#64748b;font-size:11px;line-height:1.25;';
        wrap.append(button,input,help,list);
        anchor.insertAdjacentElement('afterend',wrap);
        button.addEventListener('click',()=>input.click());
        input.addEventListener('change',()=>{
            Array.from(input.files||[]).forEach(file=>{
                const key=`${file.name}:${file.size}:${file.lastModified}`;
                if(!marineUploadedDocuments.some(item=>item.key===key))
                    marineUploadedDocuments.push({key,file});
            });
            input.value='';
            renderMarineUploadDocuments();
        });
    }

    function renderMarineUploadDocuments() {
        const list=$('marineUploadDocumentsList');
        if(!list)return;
        list.replaceChildren();
        marineUploadedDocuments.forEach(item=>{
            const row=document.createElement('div');
            row.style.cssText='display:flex;align-items:center;justify-content:space-between;gap:8px;padding:5px 8px;border:1px solid #dbe4ef;border-radius:4px;background:#fff;font-size:12px;';
            const name=document.createElement('span');
            name.textContent=item.file.name;
            name.style.cssText='overflow-wrap:anywhere;';
            const remove=document.createElement('button');
            remove.type='button'; remove.textContent='×'; remove.title='Remove file';
            remove.style.cssText='border:0;background:transparent;color:#b42318;font-size:17px;font-weight:bold;cursor:pointer;';
            remove.addEventListener('click',()=>{
                marineUploadedDocuments=marineUploadedDocuments.filter(f=>f.key!==item.key);
                renderMarineUploadDocuments();
            });
            row.append(name,remove); list.appendChild(row);
        });
    }

    async function sendMail(quoteId, quotationId) {
        const sendButton = $('sendMailButton');
        const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
        const cc = $('mailCc').value.trim().replace(/[;,]\s*$/, '');
        const subject = $('mailSubject').value.trim();
        const body = $('mailMessage').value;

        const attachExcel = !$('excelAttachment').hidden;
        const attachPdf = !$('pdfAttachment').hidden;

        const normalizeEmails = value =>
            value.split(/[;,]/).map(email => email.trim()).filter(Boolean);

        const toEmails = normalizeEmails(to);
        const ccEmails = normalizeEmails(cc);
        const validEmail = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;

        if (!toEmails.length) {
            showMailError('Enter at least one recipient.');
            return;
        }

        if (!subject) {
            showMailError('Subject is required.');
            return;
        }

        if (![...toEmails, ...ccEmails].every(email => validEmail.test(email))) {
            showMailError('Please enter valid email addresses in To and CC.');
            return;
        }

        const toSet = new Set(toEmails.map(email => email.toLowerCase()));
        if (ccEmails.some(email => toSet.has(email.toLowerCase()))) {
            showMailError('The same email address cannot be in both To and CC.');
            return;
        }

        if (!attachExcel && !attachPdf) {
            showMailError('Select at least one attachment.');
            return;
        }

        sendButton.disabled = true;
        sendButton.textContent = 'Sending Mail...';

        try {
            const msal = await resolveMarineMsalInstance();

            let account = msal.getActiveAccount();
            if (!account) account = msal.getAllAccounts()[0] || null;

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
            } catch {
                tokenResult = await msal.acquireTokenPopup({
                    account,
                    scopes: ['User.Read', 'Mail.Send']
                });
            }

            if (!tokenResult?.accessToken) {
                throw new Error('Unable to obtain Microsoft Graph access token.');
            }

            const jwt = getJwtToken();
            if (!jwt || !loginId) {
                throw new Error('Application session expired. Please log in again.');
            }

            const formats = [
                ...(attachExcel ? ['xlsx'] : []),
                ...(attachPdf ? ['pdf'] : [])
            ];

            const attachments = [];

            for (const format of formats) {
                const url =
                    `/api/marine/slips/${encodeURIComponent(quoteId)}/export` +
                    `?quotationId=${encodeURIComponent(quotationId)}` +
                    `&format=${encodeURIComponent(format)}`;

                const response = await fetch(url, {
                    headers: {
                        Authorization: `Bearer ${jwt}`,
                        'X-Login-Id': loginId
                    }
                });

                if (!response.ok) {
                    const result = await response.json().catch(() => null);
                    throw new Error(
                        result?.message || result?.title ||
                        `${format.toUpperCase()} export failed (${response.status}).`
                    );
                }

                const blob = await response.blob();
                if (!blob.size) {
                    throw new Error(`${format.toUpperCase()} attachment is empty.`);
                }

                attachments.push({
                    name: getExportFileName(
                        response.headers.get('Content-Disposition') || '',
                        quoteId,
                        format
                    ),
                    contentType: format === 'xlsx'
                        ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                        : 'application/pdf',
                    contentBytes: await new Promise((resolve, reject) => {
                        const reader = new FileReader();
                        reader.onload = () =>
                            resolve(reader.result.split(',')[1]);
                        reader.onerror = () =>
                            reject(new Error('Unable to read attachment.'));
                        reader.readAsDataURL(blob);
                    })
                });
            }

            for (const item of marineUploadedDocuments) {
                const file = item.file;
                const contentBytes = await new Promise((resolve, reject) => {
                    const reader = new FileReader();
                    reader.onload = () => resolve(String(reader.result).split(',')[1]);
                    reader.onerror = () => reject(new Error(`Unable to read ${file.name}.`));
                    reader.readAsDataURL(file);
                });
                attachments.push({
                    name: file.name,
                    contentType: file.type || 'application/octet-stream',
                    contentBytes
                });
            }

            // Simple Graph sendMail supports small messages only.
            const totalBytes = attachments.reduce(
                (sum, file) => sum + Math.floor(file.contentBytes.length * 3 / 4),
                0
            );

            if (totalBytes > 2.5 * 1024 * 1024) {
                throw new Error(
                    'Excel, PDF, and uploaded documents exceed 2.5 MB. Please reduce the file sizes before sending.'
                );
            }

            const graphUrl = 'https://graph.microsoft.com/v1.0/me/sendMail';
            const graphAttachments = attachments.map(file => ({
                '@odata.type': '#microsoft.graph.fileAttachment',
                name: file.name,
                contentType: file.contentType,
                contentBytes: file.contentBytes
            }));

            async function sendGraphMessage(message) {
                const response = await fetch(graphUrl, {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${tokenResult.accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify({
                        message: { ...message, attachments: graphAttachments },
                        saveToSentItems: true
                    })
                });
                if (!response.ok) {
                    const detail = (await response.text()).slice(0, 700);
                    throw new Error(`Microsoft Graph sendMail failed (${response.status}): ${detail}`);
                }
            }

            // Send each selected To group separately to keep other groups private.
            // CC recipients are actual CC recipients on every group email.
            const groupBuckets = new Map();
            toEmails.forEach(address => {
                const groupName = selectedRecipientGroups.get(address.toLocaleLowerCase()) ||
                    `Individual:${address.toLocaleLowerCase()}`;
                if (!groupBuckets.has(groupName)) groupBuckets.set(groupName, []);
                groupBuckets.get(groupName).push(address);
            });

            let sentGroupCount = 0;
            for (const [groupName, groupEmails] of groupBuckets.entries()) {
                const groupSet = new Set(groupEmails.map(address => address.toLocaleLowerCase()));
                await sendGraphMessage({
                    subject,
                    body: { contentType: 'Text', content: body },
                    toRecipients: groupEmails.map(address => ({
                        emailAddress: { address }
                    })),
                    ccRecipients: ccEmails
                        .filter(address => !groupSet.has(address.toLocaleLowerCase()))
                        .map(address => ({ emailAddress: { address } })),
                    bccRecipients: []
                });
                sentGroupCount++;
            }

            // Send one additional copy to the CC recipients with the complete To list
            // in the body. This does not expose other groups' addresses to To recipients
            // and avoids sending duplicate messages to the original To recipients.
            if (ccEmails.length) {
                const allToList = toEmails.map(address => `- ${address}`).join('\\n');
                const ccSummaryBody =
                    `${body}\\n\\n------------------------------\\n` +
                    `All To recipients selected for this quotation:\\n${allToList}`;
                await sendGraphMessage({
                    subject: `${subject} — To Recipients Summary`,
                    body: { contentType: 'Text', content: ccSummaryBody },
                    toRecipients: ccEmails.map(address => ({
                        emailAddress: { address }
                    })),
                    ccRecipients: [],
                    bccRecipients: []
                });
            }

            closeMail();

            if (window.Swal) {
                await Swal.fire({
                    icon: 'success',
                    title: 'Mail Sent Successfully',
                    text: `Marine quotation email sent in ${sentGroupCount} group-wise message(s). CC recipients also received a separate To-recipient summary.`,
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                alert(`Marine quotation email sent in ${sentGroupCount} group-wise message(s). CC recipients also received a To-recipient summary.`);
            }
        } catch (error) {
            console.error('Marine direct email error:', error);
            showMailError(error.message || 'Unable to send the email.');
        } finally {
            sendButton.disabled = false;
            sendButton.textContent = 'Send Mail';
        }
    }


    async function sendMailOld(quoteId, quotationId) {
        const status = $('mailMessageStatus');
        const sendButton = $('sendMailButton');
        const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
        const cc = $('mailCc').value.trim().replace(/[;,]\s*$/, '');
        const subject = $('mailSubject').value.trim();
        const attachExcel = !$('excelAttachment').hidden;
        const attachPdf = !$('pdfAttachment').hidden;
        status.hidden = true;

        if (!to) {
            showMailError('Enter at least one recipient or select a group.');
            $('mailTo').focus();
            return;
        }
        if (!subject) {
            showMailError('Subject is required.');
            $('mailSubject').focus();
            return;
        }
        if (!window.OutlookDraft.areValidAddresses(to) ||
            !window.OutlookDraft.areValidAddresses(cc)) {
            showMailError('Please enter valid email addresses in To and CC.');
            return;
        }
        if (!attachExcel && !attachPdf) {
            showMailError('Keep at least one attachment or cancel sending.');
            return;
        }

        status.hidden = false;
        status.classList.remove('success');
        status.textContent = 'Signing in and preparing Outlook draft...';
        sendButton.disabled = true;
        sendButton.textContent = 'Preparing Outlook draft...';
        const attachments = [];
        let draftWindow = null;

        try {
            draftWindow = window.OutlookDraft.openDraftWindow();
            const accessToken = await window.OutlookDraft.acquireGraphAccessToken();
            const formats = [
                ...(attachExcel ? ['xlsx'] : []),
                ...(attachPdf ? ['pdf'] : [])
            ];
            // for (const format of formats) {
            //     const url = `/api/marine/slips/${encodeURIComponent(quoteId)}/export` +
            //         `?quotationId=${encodeURIComponent(quotationId)}&format=${format}`;
            //     const fileIdentifier = marineQuoteNumber || String(quoteId);
            //     const fallbackFileName = `Marine_GenerateSlip_${fileIdentifier}.${format}`;
            //     attachments.push(await window.OutlookDraft.fetchDocument(
            //         url,
            //         loginId,
            //         fallbackFileName));
            // }

            for (const format of formats) {
                const url = `/api/marine/slips/${encodeURIComponent(quoteId)}/export` +
                    `?quotationId=${encodeURIComponent(quotationId)}&format=${format}`;

                const fileIdentifier = marineQuoteNumber || String(quoteId);
                const fallbackFileName = `Marine_GenerateSlip_${fileIdentifier}.${format}`;

                const token = getJwtToken();

                if (!token) {
                    throw new Error('Login token is missing. Please log in again.');
                }

                // attachments.push(await window.OutlookDraft.fetchDocument(
                //     url,
                //     loginId,
                //     fallbackFileName,
                //     token
                // ));

                attachments.push(await window.OutlookDraft.fetchDocument(
                    url,
                    loginId,
                    fallbackFileName,
                    getJwtToken()
                ));
            }

            const draft = await window.OutlookDraft.createOutlookDraft(accessToken, {
                to,
                cc,
                subject,
                body: $('mailMessage').value,
                attachments
            });
            closeMail();
            window.OutlookDraft.showDraftReady(attachments, draft, draftWindow);
        } catch (error) {
            window.OutlookDraft.closeDraftWindow(draftWindow);
            showMailError(error.message || 'Unable to prepare the Outlook draft.');
        } finally {
            sendButton.disabled = false;
            sendButton.textContent = 'Create Outlook Draft';
        }
    }

    function showMailError(message) {
        const status = $('mailMessageStatus');
        status.classList.remove('success');
        status.textContent = message;
        status.hidden = false;
    }
})();
