(function () {
    'use strict';

    // const q = new URLSearchParams(location.search);
    // const id = n => Number(q.get(n) || 0);
    // const loginId = Number(sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || 0);
    // const headers = loginId > 0 ? { 'X-Login-Id': String(loginId) } : {};


    const q = new URLSearchParams(location.search);
    const id = n => Number(q.get(n) || 0);

    function getIarAuthHeaders() {
        const token =
            sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';

        const loginId = Number(
            sessionStorage.getItem('loginId') ||
            sessionStorage.getItem('OTPUserID') ||
            0
        );

        return {
            ...(token ? { Authorization: `Bearer ${token}` } : {}),
            ...(loginId > 0 ? { 'X-Login-Id': String(loginId) } : {})
        };
    }

    // const loginId = Number(
    //     sessionStorage.getItem('loginId') ||
    //     sessionStorage.getItem('OTPUserID') ||
    //     0
    // );

    // const token =
    //     sessionStorage.getItem('authToken') ||
    //     localStorage.getItem('authToken') ||
    //     '';

    // const headers = {
    //     ...(token ? { Authorization: `Bearer ${token}` } : {}),
    //     ...(loginId > 0 ? { 'X-Login-Id': String(loginId) } : {})
    // };

    function esc(v) {
        return String(v ?? '').replace(/[&<>"']/g, x => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[x]));
    }
    function val(id, v) { const e = document.getElementById(id); if (e && v !== undefined && v !== null) e.value = v; }
    function dateInputValue(value) {
        if (value === undefined || value === null || value === '') return '';
        const s = String(value).trim();
        // CGL uses native input[type=date], whose value must be yyyy-MM-dd.
        const iso = s.match(/^(\d{4})-(\d{2})-(\d{2})/);
        if (iso) return `${iso[1]}-${iso[2]}-${iso[3]}`;
        const dmy = s.match(/^(\d{1,2})[\/-](\d{1,2})[\/-](\d{4})$/);
        if (dmy) return `${dmy[3]}-${String(dmy[2]).padStart(2, '0')}-${String(dmy[1]).padStart(2, '0')}`;
        const parsed = new Date(s);
        if (!Number.isNaN(parsed.getTime())) {
            return `${parsed.getFullYear()}-${String(parsed.getMonth() + 1).padStart(2, '0')}-${String(parsed.getDate()).padStart(2, '0')}`;
        }
        return '';
    }
    // ===== CLONE MODE (?clone=1) =====
    // The existing quotation is loaded and filled exactly like Edit, but all record ids are removed,
    // so the form behaves as a NEW quotation: the button says "Save Quotation" and Save sends POST
    // (insert) instead of PUT (update). The original quotation is never changed.
    function isCloneMode() { return /^(1|true)$/i.test(String(q.get('clone') || '')); }
    const CLONE_ID_KEYS = ['quoteid', 'quotationid', 'iar_quoteid', 'iar_quotationid', 'uniquenumber', 'iar_uniquenumber'];
    function stripCloneRow(o) {
        if (!o || typeof o !== 'object') return;
        Object.keys(o).forEach(function (k) {
            if (CLONE_ID_KEYS.indexOf(k.toLowerCase()) >= 0) o[k] = /unique/i.test(k) ? '' : 0;
        });
    }
    function stripCloneIds(m) {
        if (!m || typeof m !== 'object') return;
        stripCloneRow(m);
        ['Locations', 'locations', 'Claims', 'claims', 'Addons', 'addons'].forEach(function (k) {
            if (Array.isArray(m[k])) m[k].forEach(stripCloneRow);
        });
    }
    function showCloneNotice() {
        if (document.getElementById('cloneNotice')) return;
        const title = document.querySelector('.iar-title');
        if (!title) return;
        const d = document.createElement('div');
        d.id = 'cloneNotice';
        d.setAttribute('role', 'status');
        d.style.cssText = 'margin:0 0 12px;padding:10px 14px;border:1px solid #bbf7d0;border-radius:4px;background:#f0fdf4;color:#15803d;font-size:13px;font-weight:600;';
        d.textContent = 'Clone mode: values are copied from the existing quotation. Click Save Quotation to create a NEW quotation; the original will not be changed.';
        title.insertAdjacentElement('afterend', d);
    }

    function updateSaveButton() {
        const button = document.getElementById('btnSaveQuotation');
        if (!button) return;
        const quotationId = Number(document.getElementById('QuotationId')?.value || 0);
        const quoteId = Number(document.getElementById('QuoteId')?.value || 0);
        const editing = quotationId > 0 && quoteId > 0;
        button.textContent = editing ? 'Update Quotation' : 'Save Quotation';
        button.dataset.mode = editing ? 'update' : 'save';
    }
    function txt(id, v) { const e = document.getElementById(id); if (e && v !== undefined && v !== null) e.textContent = v; }
    function options(id, rows, selected) {
        const e = document.getElementById(id); if (!e) return;
        const keep = e.querySelector('option[value=""]') ? '<option value="">Select</option>' : '';
        e.innerHTML = keep + (Array.isArray(rows) ? rows : []).map(x => `<option value="${esc(x.Value ?? x.value)}">${esc(x.Text ?? x.text)}</option>`).join('');
        if (Array.isArray(selected)) Array.from(e.options).forEach(o => o.selected = selected.map(String).includes(String(o.value)));
        else if (selected !== undefined && selected !== null) e.value = String(selected);
    }

    function normalizeKeys(value) {
        if (Array.isArray(value)) return value.map(normalizeKeys);
        if (value && typeof value === 'object') {
            const o = {};
            Object.keys(value).forEach(function (key) {
                const pascal = key ? key.charAt(0).toUpperCase() + key.slice(1) : key;
                const normalized = normalizeKeys(value[key]);
                o[pascal] = normalized;
                // Keep the original key too. This makes the HTML layer tolerant
                // of ASP.NET Core's default camelCase JSON and older PascalCase APIs.
                o[key] = normalized;
            });
            return o;
        }
        return value;
    }

    function getRows(m, pascal, camel) {
        const rows = m[pascal] ?? m[camel];
        return Array.isArray(rows) ? rows : [];
    }

    function hydrate(raw) {
        const m = normalizeKeys(raw);
        window.iarInitialModel = m;
        val('QuotationId', m.QuotationId); val('QuoteId', m.QuoteId); val('ProductId', m.ProductId); val('UniqueNumber', m.UniqueNumber || q.get('uniqueNumber') || '');
        val('EntityName', m.EntityName); val('txtClientName', m.InsuredName); val('InsuredAddress', m.InsuredAddress);
        val('Email', m.Email); val('Mobile', m.Mobile); val('PolicyNumber', m.PolicyNumber); val('PolicyType', m.PolicyType);
        val('txtInceptionDate', dateInputValue(m.InceptionDate)); val('txtExpiryDate', dateInputValue(m.ExpiryDate)); val('txtProposalInception', dateInputValue(m.ProposalInception)); val('txtProposalExpiry', dateInputValue(m.ProposalExpiry));
        if (isCloneMode()) {                       // CLONE: detach from the source record
            stripCloneIds(m);
            val('QuotationId', ''); val('QuoteId', ''); val('UniqueNumber', '');
        }
        updateSaveButton();
        val('SubjectMatter', m.SubjectMatter); val('Coverage', m.Coverage); val('SpecialConditions', m.SpecialConditions); val('Notes', m.Notes);
        val('txtOdDiscount', m.OdDiscount); val('Slab1', m.Slab1); val('Slab2', m.Slab2); val('Slab3', m.Slab3); val('Slab4', m.Slab4); val('txtEqDiscount', m.EqDiscount); val('txtStfiDiscount', m.StfiDiscount); val('txtMbdDiscount', m.MbdDiscount); val('TxtMlopDiscount', m.MlopDiscount);
        if (document.getElementById('chkEarthquake')) document.getElementById('chkEarthquake').checked = !!m.Earthquake;
        if (document.getElementById('chkStfi')) document.getElementById('chkStfi').checked = !!m.Stfi;
        if (document.getElementById('chkMbd')) document.getElementById('chkMbd').checked = !!m.Mbd;
        if (document.getElementById('chkMlop')) document.getElementById('chkMlop').checked = !!m.Mlop;
        if (document.getElementById('chkKCLoadPremium')) document.getElementById('chkKCLoadPremium').checked = !!m.KCLoadPremium;;['Slab1', 'Slab2', 'Slab3', 'Slab4'].forEach(id => { const e = document.getElementById(id); if (e) e.checked = !!m[id]; });
        options('ddlListedEntityMaster', getRows(m, 'Entities', 'entities'), m.EntityId);
        ['lblFireRate', 'lblEarthquakeRate', 'lblStfiRate', 'lblMbdRate', 'lblMlopRate', 'LblServiceTaxPer'].forEach((id, i) => { }); txt('lblFireRate', Number(m.FireRate || 0).toFixed(6)); txt('lblEarthquakeRate', Number(m.EqRate || 0).toFixed(6)); txt('lblStfiRate', Number(m.StfiRate || 0).toFixed(6)); txt('lblMbdRate', Number(m.MbdRate || 0).toFixed(6)); txt('lblMlopRate', Number(m.MlopRate || 0).toFixed(6)); txt('LblServiceTaxPer', Number(m.ServiceTaxRate || 18).toFixed(2));
        options('ddlInsuranceCompany', getRows(m, 'InsuranceCompanies', 'insuranceCompanies'), m.InsuranceCompanyId);
        options('locOccupancy', getRows(m, 'Occupancies', 'occupancies'), null); options('locState', getRows(m, 'States', 'states'), null);
        options('ddlListedCompanyCode', getRows(m, 'CompanyCodesOptions', 'companyCodesOptions').length ? getRows(m, 'CompanyCodesOptions', 'companyCodesOptions') : getRows(m, 'CompanyCodes', 'companyCodes'), m.CompanyCodes || []);
        renderAddons(m.Addons || []);
        // hz renderClauses(m.StandardClauses || [], m.AdditionalClauses || [], m.SelectedClauseIds || m.selectedClauseIds || []);

        const standardClauses =
            m.StandardClauses || m.standardClauses || [];

        const additionalClauses =
            m.AdditionalClauses || m.additionalClauses || [];

        const selectedClauseIds =
            m.SelectedClauseIds ??
            m.selectedClauseIds ??
            m.SelectedClauses ??
            m.selectedClauses ??
            [];

        renderClauses(
            standardClauses,
            additionalClauses,
            selectedClauseIds
        );

    }
    function renderAddons(rows) {
        const e = document.getElementById('addonGrid'); if (!e) return;
        e.innerHTML = rows.map(x => `<div class="addon-row"><label class="addon-checkbox"><input type="checkbox" class="addon-check" data-id="${esc(x.AddonId)}" data-type="${esc(x.AddonType || '')}" ${x.Selected ? 'checked' : ''}/> ${esc(x.AddonName)}</label><input class="addon-amount" data-id="${esc(x.AddonId)}" value="${esc(x.Amount || '')}" /></div>`).join('');
    }

    function renderClauses(std, add, selectedIds) {
        const selected = new Set(
            (Array.isArray(selectedIds) ? selectedIds : [])
                .map(x => String(
                    typeof x === "object"
                        ? (x.ClauseId ?? x.clauseId ?? x.Id ?? x.id ?? "")
                        : x
                ).trim())
                .filter(Boolean)
        );

        const standardContainer =
            document.getElementById("standardClauses");

        const additionalContainer =
            document.getElementById("additionalClauses");

        function buildClauseHtml(rows) {
            return (rows || []).map(x => {
                const clauseId = String(
                    x.ClauseId ?? x.clauseId ?? x.Id ?? x.id ?? ""
                ).trim();

                const clauseName =
                    x.ClauseName ?? x.clauseName ?? x.Name ?? x.name ?? "";

                const isSelected =
                    x.Selected === true ||
                    x.selected === true ||
                    selected.has(clauseId);

                return `
                <label class="addon-checkbox">
                    <input
                        type="checkbox"
                        class="clause-check"
                        value="${esc(clauseId)}"
                        data-addon="${esc(x.AddonId ?? x.addonId ?? "")}"
                        ${isSelected ? "checked" : ""}
                    />
                    ${esc(clauseName)}
                </label>`;
            }).join("");
        }

        if (standardContainer) {
            standardContainer.innerHTML = buildClauseHtml(std);
        }

        if (additionalContainer) {
            additionalContainer.innerHTML = buildClauseHtml(add);
        }

        console.log("Selected clause IDs from API:", [...selected]);
        console.log(
            "Checked clauses after rendering:",
            Array.from(document.querySelectorAll(".clause-check:checked"))
                .map(x => ({ id: x.value, name: x.parentElement.textContent.trim() }))
        );
    }

    function renderClausesold(std, add, selectedIds) {
        // Saved quotations can return selected IDs separately from the lookup rows.
        // Apply both sources so edit mode restores checked clauses reliably.
        const selected = new Set((Array.isArray(selectedIds) ? selectedIds : []).map(v => String(v).trim()));
        const a = document.getElementById('standardClauses'), b = document.getElementById('additionalClauses');
        if (a) a.innerHTML = (std || []).map(x => `<label class="addon-checkbox"><input type="checkbox" class="clause-check" value="${esc(x.ClauseId)}" data-addon="${esc(x.AddonId || '')}" ${(x.Selected || x.selected || selected.has(String(x.ClauseId ?? x.clauseId ?? '').trim())) ? 'checked' : ''}/> ${esc(x.ClauseName ?? x.clauseName ?? '')}</label>`).join('');
        if (b) b.innerHTML = (add || []).map(x => `<label class="addon-checkbox"><input type="checkbox" class="clause-check" value="${esc(x.ClauseId)}" data-addon="${esc(x.AddonId || '')}" ${(x.Selected || x.selected || selected.has(String(x.ClauseId ?? x.clauseId ?? '').trim())) ? 'checked' : ''}/> ${esc(x.ClauseName ?? x.clauseName ?? '')}</label>`).join('');
    }
    function setValidation(id, message) {
        const input = document.getElementById(id);
        if (!input) return;
        input.classList.toggle('is-invalid', !!message);
        let error = document.getElementById(id + 'Error');
        if (!error) {
            error = document.createElement('span');
            error.id = id + 'Error';
            error.className = 'validation iar-client-error';
            input.insertAdjacentElement('afterend', error);
        }
        error.textContent = message || '';
        error.style.display = message ? 'block' : 'none';
    }

    function validateContactFields(showAlert) {
        const email = String(document.getElementById('Email')?.value || '').trim();
        const mobile = String(document.getElementById('Mobile')?.value || '').trim();
        const emailOk = /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email);
        const mobileOk = /^[6-9]\d{9}$/.test(mobile);
        setValidation('Email', email ? (emailOk ? '' : 'Please enter a valid Email Address.') : 'Email Address is required.');
        setValidation('Mobile', mobile ? (mobileOk ? '' : 'Please enter a valid 10-digit Mobile Number starting with 6-9.') : 'Mobile Number is required.');
        const ok = emailOk && mobileOk;
        if (!ok && showAlert && window.Swal) {
            Swal.fire({ icon: 'warning', title: 'Validation', text: !emailOk ? 'Please enter a valid Email Address.' : 'Please enter a valid 10-digit Mobile Number starting with 6-9.' });
        }
        return ok;
    }

    function bindContactValidation() {
        const email = document.getElementById('Email');
        const mobile = document.getElementById('Mobile');
        if (email) {
            email.type = 'email';
            email.autocomplete = 'email';
            email.addEventListener('input', function () { setValidation('Email', /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(this.value.trim()) ? '' : 'Please enter a valid Email Address.'); });
            email.addEventListener('blur', function () { validateContactFields(false); });
        }
        if (mobile) {
            mobile.inputMode = 'numeric';
            mobile.autocomplete = 'tel';
            mobile.addEventListener('input', function () { this.value = this.value.replace(/\D/g, '').slice(0, 10); setValidation('Mobile', /^[6-9]\d{9}$/.test(this.value) ? '' : 'Please enter a valid 10-digit Mobile Number starting with 6-9.'); });
            mobile.addEventListener('blur', function () { validateContactFields(false); });
        }
    }

    async function boot() {
        try {
            const url = `/api/iar/premium-calc?quotationId=${id('quotationId')}&quoteId=${id('quoteId')}`;
            const r = await fetch(url, { headers: getIarAuthHeaders(), cache: 'no-store' }); if (!r.ok) throw new Error('Unable to load IAR quotation.');
            const m = await r.json(); hydrate(m);
            if (isCloneMode()) showCloneNotice();
            bindContactValidation();
            // Load the IAR interaction script only after the API model has been
            // hydrated. Waiting for onload is important: the page uses inline
            // handlers such as openClaimDetails()/saveClaimDetails().
            await new Promise((resolve, reject) => {
                const existing = document.querySelector('script[data-iar-premium-script]');
                if (existing) { resolve(); return; }
                const script = document.createElement('script');
                // script.src='/IAR/iar-premium-calc.js?v=20261012-2';
                script.src = '/IAR/iar-premium-calc.js?v=20261127-2';
                script.dataset.iarPremiumScript = '1';
                script.onload = resolve;
                script.onerror = () => reject(new Error('Unable to load IAR premium calculation JavaScript.'));
                document.body.appendChild(script);
            });

            window.addToCompare = function () {

                const quoteId = Number(
                    document.getElementById('QuoteId')?.value || 0
                );

                const quotationId = Number(
                    document.getElementById('QuotationId')?.value || 0
                );

                const productId = Number(
                    document.getElementById('ProductId')?.value || 0
                );

                if (quoteId <= 0 || quotationId <= 0) {
                    alert('Please save the quotation before comparison.');
                    return;
                }

                const compareUrl =
                    '/IAR/AddToCompare.html' +
                    '?quoteId=' + encodeURIComponent(quoteId) +
                    '&quotationId=' + encodeURIComponent(quotationId) +
                    '&productId=' + encodeURIComponent(productId);

                window.location.href = compareUrl;
            };

            if (typeof window.enrichIarLocationDisplayNames === 'function') window.enrichIarLocationDisplayNames();
            const form = document.getElementById('iarQuotationForm');
            if (form) {
                form.addEventListener('submit', async function (e) {
                    e.preventDefault();
                    const button = document.getElementById('btnSaveQuotation');
                    if (button?.dataset.saving === '1') return;
                    if (!validateContactFields(true)) return;
                    if (typeof window.validateIarContactFields === 'function' && !window.validateIarContactFields()) return;
                    if (typeof window.serializeIarForApi === 'function') window.serializeIarForApi();

                    if (button) {
                        button.dataset.saving = '1';
                        button.disabled = true;
                    }
                    try {
                        const payload = collectModel();
                        const edit = Number(payload.QuotationId) > 0 && Number(payload.QuoteId) > 0;
                        const endpoint = edit
                            ? `/api/iar/quotations/${payload.QuoteId}/${payload.QuotationId}`
                            : '/api/iar/quotations';
                        const response = await fetch(endpoint, {
                            method: edit ? 'PUT' : 'POST',
                            // headers: {'Content-Type':'application/json','Accept':'application/json',...headers},
                            headers: {
                                'Content-Type': 'application/json',
                                'Accept': 'application/json',
                                ...getIarAuthHeaders()
                            },
                            body: JSON.stringify(payload)
                        });
                        const raw = await response.text();
                        let data = {};
                        try { data = raw ? JSON.parse(raw) : {}; } catch (_) { data = { message: raw }; }
                        if (!response.ok) {
                            const msg = data.message || data.Message || data.title ||
                                (data.errors ? Object.values(data.errors).flat().join(' ') : '') ||
                                `Unable to ${edit ? 'update' : 'save'} quotation.`;
                            if (window.Swal) await Swal.fire({ icon: 'error', title: edit ? 'Update Quotation' : 'Save Quotation', text: msg });
                            else alert(msg);
                            return;
                        }

                        // Support both direct and wrapped API responses, camelCase and PascalCase.
                        const result = data.data || data.result || data;
                        const savedQuotationId = Number(result.quotationId ?? result.QuotationId ?? payload.QuotationId ?? 0);
                        const savedQuoteId = Number(result.quoteId ?? result.QuoteId ?? payload.QuoteId ?? 0);
                        const unique = String(result.uniqueNumber ?? result.UniqueNumber ?? payload.UniqueNumber ?? '');
                        if (savedQuotationId <= 0 || savedQuoteId <= 0) {
                            const msg = 'The API reported success but did not return valid QuoteId and QuotationId values.';
                            if (window.Swal) await Swal.fire({ icon: 'error', title: 'Quotation IDs missing', text: msg });
                            else alert(msg);
                            return;
                        }

                        val('QuotationId', savedQuotationId);
                        val('QuoteId', savedQuoteId);
                        val('UniqueNumber', unique);
                        updateSaveButton();
                        const successText = (result.message || result.Message) ||
                            (edit ? 'Quotation updated successfully.' : 'Quotation saved successfully.');
                        if (window.Swal) {
                            await Swal.fire({
                                icon: 'success', title: edit ? 'Quotation Updated' : 'Quotation Saved',
                                text: unique ? `${successText} Unique Number: ${unique}` : successText,
                                timer: 2200, showConfirmButton: false
                            });
                        } else {
                            alert(unique ? `${successText} Unique Number: ${unique}` : successText);
                        }
                        location.href = `/IAR/PremiumCalc.html?quotationId=${savedQuotationId}&quoteId=${savedQuoteId}&productId=${payload.ProductId || 0}&uniqueNumber=${encodeURIComponent(unique)}&success=1`;
                    } catch (saveError) {
                        console.error('IAR Save/Update error', saveError);
                        const msg = saveError?.message || 'Unable to save quotation.';
                        if (window.Swal) await Swal.fire({ icon: 'error', title: 'Save/Update Quotation', text: msg });
                        else alert(msg);
                    } finally {
                        if (button) {
                            button.disabled = false;
                            delete button.dataset.saving;
                        }
                        updateSaveButton();
                    }
                });
            }

            updateSaveButton();
        } catch (e) { console.error(e); alert(e.message || 'Unable to load IAR page.'); }
    }
    function collectModel() {
        const get = id => document.getElementById(id)?.value || '';
        const checked = id => !!document.getElementById(id)?.checked;
        const parse = v => Number(String(v || 0).replace(/,/g, '')) || 0;
        const state = window.iarInitialModel || {};
        const clientState = typeof window.getIarClientState === 'function'
            ? window.getIarClientState()
            : state;

        // IMPORTANT: do not spread the complete lookup model into the POST body.
        // The API only needs the editable quotation fields. Sending SelectListItem
        // lookup objects back was the reason the model binder could receive a null
        // quotation on some browsers/runtime combinations.
        return {
            QuotationId: parse(get('QuotationId')),
            QuoteId: parse(get('QuoteId')),
            UniqueNumber: get('UniqueNumber'),
            ProductId: parse(get('ProductId')),
            EntityId: get('ddlListedEntityMaster'),
            EntityName: get('EntityName'),
            CompanyCodes: Array.from(document.getElementById('ddlListedCompanyCode')?.selectedOptions || []).map(x => String(x.value)),
            InsuredName: get('txtClientName'),
            InsuredAddress: get('InsuredAddress'),
            Email: get('Email'),
            Mobile: get('Mobile'),
            PolicyNumber: get('PolicyNumber'),
            InsuranceCompanyId: String(get('ddlInsuranceCompany') || '0'),
            PolicyType: get('PolicyType'),
            InceptionDate: get('txtInceptionDate'),
            ExpiryDate: get('txtExpiryDate'),
            ProposalInception: get('txtProposalInception'),
            ProposalExpiry: get('txtProposalExpiry'),
            SubjectMatter: get('SubjectMatter'),
            Coverage: get('Coverage'),
            SpecialConditions: get('SpecialConditions'),
            Notes: get('Notes'),
            OdDiscount: parse(get('txtOdDiscount')),
            EqDiscount: parse(get('txtEqDiscount')),
            StfiDiscount: parse(get('txtStfiDiscount')),
            MbdDiscount: parse(get('txtMbdDiscount')),
            MlopDiscount: parse(get('TxtMlopDiscount')),
            Earthquake: checked('chkEarthquake'),
            Stfi: checked('chkStfi'),
            Mbd: checked('chkMbd'),
            Flop: checked('chkFlop'),
            Mlop: checked('chkMlop'),
            KCLoadPremium: checked('chkKCLoadPremium'),
            Slab1: checked('Slab1'), Slab2: checked('Slab2'), Slab3: checked('Slab3'), Slab4: checked('Slab4'),
            FireRate: parse(document.getElementById('lblFireRate')?.textContent),
            EqRate: parse(document.getElementById('lblEarthquakeRate')?.textContent),
            StfiRate: parse(document.getElementById('lblStfiRate')?.textContent),
            MbdRate: parse(document.getElementById('lblMbdRate')?.textContent),
            FlopRate: parse(document.getElementById('lblFlopRate')?.textContent),
            MlopRate: parse(document.getElementById('lblMlopRate')?.textContent),
            ServiceTaxRate: parse(document.getElementById('LblServiceTaxPer')?.textContent) || 18,
            Locations: Array.isArray(clientState?.Locations) ? clientState.Locations : [],
            Claims: Array.isArray(clientState?.Claims) ? clientState.Claims : [],
            Addons: Array.isArray(clientState?.Addons) ? clientState.Addons : [],
            SelectedClauseIds: Array.isArray(clientState?.SelectedClauseIds) ? clientState.SelectedClauseIds : []
        };
    }

    // ===== Button clicks (replaces inline onclick="" attributes) =====
    // PremiumCalc.html buttons carry data-iar-click="functionName[:argument]". The functions themselves
    // (openLocation, saveLocation, toggleIARSection ...) are defined on window by iar-premium-calc.js.
    window.iarSetAllAddons = function (checked) {
        const boxes = document.querySelectorAll('#addonGrid input[type="checkbox"]');
        boxes.forEach(function (cb) {
            if (cb.checked !== checked) {
                cb.checked = checked;
                cb.dispatchEvent(new Event('change', { bubbles: true }));
            }
        });
        if (typeof window.recalculateQuotation === 'function') window.recalculateQuotation();
        if (!boxes.length && window.Swal) {
            Swal.fire({ icon: 'info', title: 'Add On Covers', text: 'Add-on covers are not loaded yet.' });
        }
    };
    document.addEventListener('click', function (e) {
        const el = e.target && e.target.closest ? e.target.closest('[data-iar-click]') : null;
        if (!el) return;
        const parts = String(el.getAttribute('data-iar-click')).split(':');
        const name = parts[0];
        let arg = parts.length > 1 ? parts[1] : undefined;
        if (arg === 'true') arg = true;
        if (arg === 'false') arg = false;
        if (name === 'goBack') { window.history.back(); return; }
        const fn = window[name];
        if (typeof fn === 'function') fn(arg);
    });

    window.serializeIarForApi = () => { };
    document.addEventListener('DOMContentLoaded', boot);



    window.addToCompare = function () {

        const quoteId = Number(
            document.getElementById('QuoteId')?.value || 0
        );

        const quotationId = Number(
            document.getElementById('QuotationId')?.value || 0
        );

        const productId = Number(
            document.getElementById('ProductId')?.value || 0
        );

        if (quoteId <= 0 || quotationId <= 0) {

            if (window.Swal) {
                Swal.fire({
                    icon: 'warning',
                    title: 'Quotation Not Saved',
                    text: 'Please save the quotation before comparison.'
                });
            } else {
                alert('Please save the quotation before comparison.');
            }

            return;
        }

        const compareUrl =
            `/IAR/AddToCompare.html?quoteId=${encodeURIComponent(quoteId)}` +
            `&quotationId=${encodeURIComponent(quotationId)}` +
            `&productId=${encodeURIComponent(productId)}`;

        window.location.href = compareUrl;
    };

})();