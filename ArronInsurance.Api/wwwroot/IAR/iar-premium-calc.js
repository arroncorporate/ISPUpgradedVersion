(function ($) {
    "use strict";

    const maxLocations = 25;
    let locations = Array.isArray(window.iarInitialModel?.Locations)
        ? window.iarInitialModel.Locations
        : [];
    let editIndex = -1;

    // Claims (server list first, then client edits)
    let claims = Array.isArray(window.iarInitialModel?.Claims) ? window.iarInitialModel.Claims : [];
    const claimYears = (Array.isArray(window.iarInitialModel?.ClaimYears) && window.iarInitialModel.ClaimYears.length)
        ? window.iarInitialModel.ClaimYears
        : (() => {
            const y = new Date().getFullYear();
            return Array.from({ length: 5 }, (_, i) => `${y - 5 + i}-${y - 4 + i}`);
        })();

    function url(name, fallback) {
        return $("#iarQuotationForm").data(name) || fallback;
    }

    // Read the latest token for every API request.
    function getIarAuthHeaders() {
        const token =
            sessionStorage.getItem("authToken") ||
            localStorage.getItem("authToken") ||
            "";

        const loginId = Number(
            sessionStorage.getItem("loginId") ||
            sessionStorage.getItem("OTPUserID") ||
            0
        );

        return {
            ...(token ? { Authorization: `Bearer ${token}` } : {}),
            ...(loginId > 0 ? { "X-Login-Id": String(loginId) } : {})
        };
    }

    // Authenticated JSON GET helper. Works for both path parameters and query parameters.
    function getIarJson(endpoint, data) {
        return $.ajax({
            url: endpoint,
            method: "GET",
            data: data || {},
            dataType: "json",
            headers: getIarAuthHeaders(),
            cache: false
        });
    }

    function n(v) {
        if (v === null || v === undefined || v === "") return 0;
        return parseFloat(String(v).replace(/,/g, "")) || 0;
    }

    function indian(v) {
        return new Intl.NumberFormat("en-IN", {
            maximumFractionDigits: 0
        }).format(n(v));
    }

    function rate(v) {
        return n(v).toFixed(3);
    }

    function value(id) { return $("#" + id).val(); }
    function checked(id) { return $("#" + id).is(":checked"); }
    function set(id, v) { $("#" + id).val(v ?? ""); }
    function text(id, v) { $("#" + id).text(v ?? ""); }

    function initSelect2() {
        $("#ddlListedEntityMaster,#ddlInsuranceCompany,#locOccupancy,#locState,#locDistrict,#locCompany")
            .select2({ width: "100%" });

        $("#ddlListedCompanyCode").select2({
            width: "100%",
            closeOnSelect: false
        });
    }

    function autoExpiry(fromId, toId) {
        const raw = value(fromId);
        if (!raw) return;

        let year, month, day;
        let p = raw.match(/^(\d{4})-(\d{2})-(\d{2})$/);
        const nativeDate = document.getElementById(fromId)?.type === "date";

        if (p) {
            year = parseInt(p[1], 10);
            month = parseInt(p[2], 10);
            day = parseInt(p[3], 10);
        } else {
            p = raw.match(/^(\d{1,2})\/(\d{1,2})\/(\d{4})$/);
            if (!p) return;
            day = parseInt(p[1], 10);
            month = parseInt(p[2], 10);
            year = parseInt(p[3], 10);
        }

        const d = new Date(Date.UTC(year, month - 1, day));
        if (d.getUTCFullYear() !== year || d.getUTCMonth() !== month - 1 || d.getUTCDate() !== day) return;
        d.setUTCDate(d.getUTCDate() + 364);

        const yyyy = d.getUTCFullYear();
        const mm = String(d.getUTCMonth() + 1).padStart(2, "0");
        const dd = String(d.getUTCDate()).padStart(2, "0");
        set(toId, nativeDate ? `${yyyy}-${mm}-${dd}` : `${dd}/${mm}/${yyyy}`);
    }

    function bindEntity() {
        $("#ddlListedEntityMaster").on("change", function () {
            const entityId = $(this).val();
            $("#ddlListedCompanyCode").empty().trigger("change");

            if (!entityId || entityId === "0") return;

            const endpoint = url("companyCodeUrl", "/IAR/CompanyCodes");
            const request = endpoint.indexOf("/api/iar/company-codes") >= 0
                ? getIarJson(endpoint.replace(/\/$/, "") + "/" + encodeURIComponent(entityId))
                : getIarJson(endpoint, { entityId: entityId });
            request.done(function (rows) {
                    rows.forEach(function (x) {
                        $("#ddlListedCompanyCode").append(
                            new Option(x.text, x.value, false, false)
                        );
                    });
                    $("#ddlListedCompanyCode").trigger("change");
                });
        });

        $("#ddlListedCompanyCode").on("change", function () {
            const selected = $(this).val() || [];
            $("#SelectedCompanyCodes").val(selected.join(", "));

            const names = [];
            $(this).find("option:selected").each(function () {
                names.push($(this).text().replace(/\s*\([^)]*\)\s*$/, ""));
            });

            $("#txtClientName").val(names.join(", "));
            syncLocationCompanyOptions(names);
        });
    }

    function syncLocationCompanyOptions(names) {
        const $select = $("#locCompany");
        const current = $select.val();
        $select.empty().append(new Option("Select", ""));

        (names || []).forEach(function (name) {
            $select.append(new Option(name, name));
        });

        if (current) $select.val(current).trigger("change");

        const $claim = $("#ddlClaimCompanyNameDisplay");
        const claimCurrent = $claim.val();
        $claim.empty().append(new Option("Select", ""));
        (names || []).forEach(function (name) { $claim.append(new Option(name, name)); });
        if (claimCurrent) $claim.val(claimCurrent);
    }

    async function loadDistrictOptions(stateId, selectedDistrict) {
        const $district = $("#locDistrict");
        $district.empty().append(new Option("Select Data", ""));
        if (!stateId) {
            $district.trigger("change");
            return;
        }

        const endpoint = url("districtUrl", "/IAR/Districts");
        try {
            const rows = endpoint.indexOf("/api/iar/districts") >= 0
                ? await getIarJson(endpoint.replace(/\/$/, "") + "/" + encodeURIComponent(stateId))
                : await getIarJson(endpoint, { stateId: stateId });

            (Array.isArray(rows) ? rows : []).forEach(function (x) {
                const value = x.value ?? x.Value ?? "";
                const textValue = x.text ?? x.Text ?? value;
                $district.append(new Option(textValue, value));
            });

            if (selectedDistrict !== undefined && selectedDistrict !== null && selectedDistrict !== "") {
                const wanted = String(selectedDistrict);
                if (!$district.find(`option[value=\"${wanted.replace(/\"/g, '\\"')}\"]`).length) {
                    const fallbackText = window.iarEditingDistrictName || wanted;
                    $district.append(new Option(fallbackText, wanted));
                }
                $district.val(wanted);
            }
            $district.trigger("change");
        } catch (e) {
            console.error("Unable to load districts", e);
            if (selectedDistrict) {
                $district.append(new Option(window.iarEditingDistrictName || String(selectedDistrict), String(selectedDistrict)));
                $district.val(String(selectedDistrict)).trigger("change");
            }
        }
    }

    function bindState() {
        $("#locState").on("change", function () {
            loadDistrictOptions($(this).val());
        });

        $("#locDistrict,#locOccupancy").on("change", loadLocationRates);
    }

    function loadLocationRates() {
        const occupancyId = $("#locOccupancy").val();
        const stateId = $("#locState").val();
        const districtId = $("#locDistrict").val();

        if (!occupancyId || occupancyId === "0" || !stateId || !districtId) {
            return;
        }

        getIarJson(url("ratesUrl", "/IAR/LocationRates"), {
            occupancyId: occupancyId,
            inceptionDate: $("#txtInceptionDate").val(),
            countryId: 1,
            stateId: stateId,
            districtId: districtId
        }).done(function (r) {
            $("#lblFireRate").text(n(r.fireRate).toFixed(6));
            $("#lblStfiRate").text(n(r.stfiRate).toFixed(6));
            $("#lblMbdRate").text(n(r.mbdRate).toFixed(6));
            $("#lblMlopRate").text(n(r.mlopRate).toFixed(6));
            $("#lblEarthquakeRate").text(n(r.eqRate).toFixed(6));
            $("#LblServiceTaxPer").text(n(r.serviceTaxRate).toFixed(2));

            $("#locEQZone").text(r.zone || "-");
            recalcLocation();
            recalculateQuotation();
        });
    }

    function locSI() {
        return n(value("locBuildingAmount")) +
            n(value("locPnMAmount")) +
            n(value("locFFFAmount")) +
            n(value("locStockAmount")) +
            n(value("locOtherAmount"));
    }

    function recalcLocation() {
        const si = locSI();
        const fireRate = n($("#lblFireRate").text());
        const eqRate = n($("#lblEarthquakeRate").text());
        const stfiRate = n($("#lblStfiRate").text());
        const mbdRate = n($("#lblMbdRate").text());
        const mlopRate = n($("#lblMlopRate").text());

        const od = n(value("locOdDiscount"));
        const eqD = n(value("locEqDiscount"));
        const stfiD = n(value("locStfiDiscount"));
        const mbdD = n(value("locMbdDiscount"));
        const mlopD = n(value("locMlopDiscount"));

        const finalFire = fireRate * (1 - od / 100);
        const finalEq = eqRate * (1 - eqD / 100);
        const finalStfi = stfiRate * (1 - stfiD / 100);
        const finalMbd = mbdRate * (1 - mbdD / 100);
        const finalMlop = mlopRate * (1 - mlopD / 100);

        const pnM = n(value("locPnMAmount"));
        const mbdAmount = n(value("locMBDAmount"));
        const mlopAmount = n(value("locMLOPAmount"));

        const firePrem = si * finalFire / 1000;
        const eqPrem = checked("locEqChecked") ? si * finalEq / 1000 : 0;
        const stfiPrem = checked("locStfiChecked") ? si * finalStfi / 1000 : 0;
        const mbdPrem = checked("locMbdChecked") ? mbdAmount * finalMbd / 1000 : 0;
        const mlopPrem = checked("locMlopChecked") ? mlopAmount * finalMlop / 1000 : 0;

        text("locTotalSI", indian(si));
        text("locEqAmount", indian(si));
        text("locStfiAmount", indian(si));
        text("locMbdAmount", indian(mbdAmount));
        text("locMlopAmount", indian(mlopAmount));

        text("locFireRate", rate(finalFire));
        text("locEqRate", rate(finalEq));
        text("locStfiRate", rate(finalStfi));
        text("locMbdRate", rate(finalMbd));
        text("locMlopRate", rate(finalMlop));

        text("locFirePremium", indian(firePrem));
        text("locEqPremium", indian(eqPrem));
        text("locStfiPremium", indian(stfiPrem));
        text("locMbdPremium", indian(mbdPrem));
        text("locMlopPremium", indian(mlopPrem));
    }

    function readLocation() {
        const si = locSI();

        return {
            LocationNo: parseInt(value("locNo") || "1", 10),
            LocationName: value("locCompany") || "",
            InsuredName: $("#txtClientName").val() || "",
            Address: $("#InsuredAddress").val() || "",
            OccupancyId: value("locOccupancy") || "",
            Occupancy: $("#locOccupancy option:selected").text() || "",
            Country: "1",
            State: value("locState") || "",
            StateName: $("#locState option:selected").text() || "",
            District: value("locDistrict") || "",
            DistrictName: $("#locDistrict option:selected").text() || "",
            EQZone: $("#locEQZone").text() || "",

            BuildingDescription: value("locBuildingDescription") || "",
            BuildingAmount: n(value("locBuildingAmount")),
            PnMDescription: value("locPnMDescription") || "",
            PnMAmount: n(value("locPnMAmount")),
            FFFDescription: value("locFFFDescription") || "",
            FFFAmount: n(value("locFFFAmount")),
            StockDescription: value("locStockDescription") || "",
            StockAmount: n(value("locStockAmount")),
            OtherDescription: value("locOtherDescription") || "",
            OtherAmount: n(value("locOtherAmount")),
            MBDDescription: value("locMBDDescription") || "",
            MBDAmount: n(value("locMBDAmount")),
            FLOPDescription: value("locFLOPDescription") || "",
            FLOPAmount: n(value("locFLOPAmount")),
            MLOPDescription: value("locMLOPDescription") || "",
            MLOPAmount: n(value("locMLOPAmount")),

            FireRate: n($("#locFireRate").text()),
            FirePremium: n($("#locFirePremium").text()),
            EqRate: n($("#locEqRate").text()),
            EqPremium: n($("#locEqPremium").text()),
            StfiRate: n($("#locStfiRate").text()),
            StfiPremium: n($("#locStfiPremium").text()),
            MbdRate: n($("#locMbdRate").text()),
            MbdPremium: n($("#locMbdPremium").text()),
            FlopRate: 0,
            FlopPremium: 0,
            MlopRate: n($("#locMlopRate").text()),
            MlopPremium: n($("#locMlopPremium").text()),
            NetPremium:
                n($("#locFirePremium").text()) +
                n($("#locEqPremium").text()) +
                n($("#locStfiPremium").text()) +
                n($("#locMbdPremium").text()) +
                n($("#locMlopPremium").text()),

            OdDiscount: n(value("locOdDiscount")),
            EqDiscount: n(value("locEqDiscount")),
            StfiDiscount: n(value("locStfiDiscount")),
            MbdDiscount: n(value("locMbdDiscount")),
            MlopDiscount: n(value("locMlopDiscount")),

            EqChecked: checked("locEqChecked"),
            StfiChecked: checked("locStfiChecked"),
            MbdChecked: checked("locMbdChecked"),
            FlopChecked: true,
            MlopChecked: checked("locMlopChecked")
        };
    }

    function ensureSelectOption(selectId, valueToSet, displayText) {
        const $select = $("#" + selectId);
        if (!$select.length || valueToSet === undefined || valueToSet === null || valueToSet === "") return;
        const wanted = String(valueToSet);
        if (!$select.find("option").filter(function () { return String($(this).val()) === wanted; }).length) {
            $select.append(new Option(displayText || wanted, wanted));
        }
        $select.val(wanted).trigger("change");
    }

    async function loadLocation(x) {
        x = x || {};
        editIndex = locations.findIndex(y => Number(y.LocationNo) === Number(x.LocationNo));

        const companyName = x.LocationName ?? x.CompanyName ?? x.Company ?? x.InsuredName ?? "";
        const occupancyId = x.OccupancyId ?? x.occupancyId ?? "";
        const occupancyName = x.OccupancyName ?? x.Occupancy ?? "";
        const stateId = x.State ?? x.state ?? "";
        const districtId = x.District ?? x.district ?? "";

        set("locNo", x.LocationNo);
        ensureSelectOption("locCompany", companyName, companyName);
        ensureSelectOption("locOccupancy", occupancyId, occupancyName);
        ensureSelectOption("locState", stateId, x.StateName || stateId);
        window.iarEditingDistrictName = x.DistrictName || districtId;
        await loadDistrictOptions(stateId, districtId);
        window.iarEditingDistrictName = "";

        text("locEQZone", x.EQZone || x.Zone || "-");

        set("locBuildingDescription", x.BuildingDescription);
        set("locBuildingAmount", x.BuildingAmount);
        set("locPnMDescription", x.PnMDescription);
        set("locPnMAmount", x.PnMAmount);
        set("locFFFDescription", x.FFFDescription);
        set("locFFFAmount", x.FFFAmount);
        set("locStockDescription", x.StockDescription);
        set("locStockAmount", x.StockAmount);
        set("locOtherDescription", x.OtherDescription);
        set("locOtherAmount", x.OtherAmount);
        set("locMBDDescription", x.MBDDescription);
        set("locMBDAmount", x.MBDAmount);
        set("locFLOPDescription", x.FLOPDescription);
        set("locFLOPAmount", x.FLOPAmount);
        set("locMLOPDescription", x.MLOPDescription);
        set("locMLOPAmount", x.MLOPAmount);

        set("locOdDiscount", x.OdDiscount);
        set("locEqDiscount", x.EqDiscount);
        set("locStfiDiscount", x.StfiDiscount);
        set("locMbdDiscount", x.MbdDiscount);
        set("locMlopDiscount", x.MlopDiscount);

        $("#locEqChecked").prop("checked", !!x.EqChecked);
        $("#locStfiChecked").prop("checked", !!x.StfiChecked);
        $("#locMbdChecked").prop("checked", !!x.MbdChecked);
        $("#locMlopChecked").prop("checked", !!x.MlopChecked);

        recalcLocation();
        // IMPORTANT: do not clear the values we just loaded when editing.
        // openLocation() clears the form only for a brand-new location.
        openLocation(false);
    }

    function renderLocations() {
        const $body = $("#locationGridBody").empty();

        locations.sort((a, b) => a.LocationNo - b.LocationNo);

        locations.forEach(function (x, index) {
            if (!x.StateName && x.State) {
                const opt = $(`#locState option[value="${String(x.State).replace(/"/g, "\\\"")}"]`);
                if (opt.length) x.StateName = opt.text();
            }
            if (!x.DistrictName && x.District) {
                const opt = $(`#locDistrict option[value="${String(x.District).replace(/"/g, "\\\"")}"]`);
                if (opt.length) x.DistrictName = opt.text();
            }
        });

        locations.forEach(function (x, index) {
            $body.append(`
                <tr>
                    <td>${x.LocationNo}</td>
                    <td>${escapeHtml(x.LocationName)}</td>
                    <td>${escapeHtml(x.Occupancy)}</td>
                    <td>${escapeHtml(x.StateName || x.State)}</td>
                    <td>${escapeHtml(x.DistrictName || x.District)}</td>
                    <td>${escapeHtml(x.EQZone)}</td>
                    <td>${indian(x.BuildingAmount + x.PnMAmount + x.FFFAmount + x.StockAmount + x.OtherAmount)}</td>
                    <td>${indian(x.FirePremium)}</td>
                    <td>${indian(x.NetPremium)}</td>
                    <td>
                        <button type="button" class="grid-action" data-edit="${index}">Edit</button>
                        <button type="button" class="grid-action danger" data-delete="${index}">Delete</button>
                    </td>
                </tr>`);
        });

        $("#lblLocationCountTop").text(`${locations.length} of ${maxLocations}`);

        $("#locationGridBody [data-edit]").on("click", function () {
            loadLocation(locations[parseInt($(this).data("edit"), 10)]);
        });

        $("#locationGridBody [data-delete]").on("click", function () {
            const index = parseInt($(this).data("delete"), 10);
            locations.splice(index, 1);
            locations.forEach((x, i) => x.LocationNo = i + 1);
            renderLocations();
            recalculateQuotation();
        });
    }

    async function enrichLocationDisplayNames() {
        const stateMap = {};
        $("#locState option").each(function () {
            if ($(this).val()) stateMap[String($(this).val())] = $(this).text();
        });
        const stateIds = [...new Set(locations.map(x => String(x.State || "")).filter(Boolean))];
        const districtMap = {};
        await Promise.all(stateIds.map(async function (stateId) {
            try {
                const rows = await getIarJson("/api/iar/districts/" + encodeURIComponent(stateId));
                (Array.isArray(rows) ? rows : []).forEach(function (r) {
                    const value = String(r.value ?? r.Value ?? "");
                    if (value) districtMap[stateId + "|" + value] = String(r.text ?? r.Text ?? "");
                });
            } catch (_) { /* keep stored IDs as fallback */ }
        }));
        locations.forEach(function (x) {
            if (!x.StateName || /^\d+$/.test(String(x.StateName))) x.StateName = stateMap[String(x.State)] || x.StateName || x.State || "";
            const key = String(x.State || "") + "|" + String(x.District || "");
            if (!x.DistrictName || /^\d+$/.test(String(x.DistrictName))) x.DistrictName = districtMap[key] || x.DistrictName || x.District || "";
        });
        renderLocations();
    }

    function saveLocation() {
        const insured = $("#txtClientName").val();
        const occupancy = $("#locOccupancy").val();
        const state = $("#locState").val();
        const district = $("#locDistrict").val();

        if (!insured) return Swal.fire("Validation", "Insured name is mandatory.", "warning");
        if (!occupancy || occupancy === "0") return Swal.fire("Validation", "Please select Occupancy.", "warning");
        if (!state) return Swal.fire("Validation", "Please select State.", "warning");
        if (!district) return Swal.fire("Validation", "Please select District.", "warning");

        if (editIndex < 0 && locations.length >= maxLocations) {
            return Swal.fire("Validation", "Maximum 25 locations can be added.", "warning");
        }

        const loc = readLocation();

        if (editIndex >= 0) {
            locations[editIndex] = loc;
        } else {
            loc.LocationNo = locations.length + 1;
            locations.push(loc);
        }

        renderLocations();
        recalculateQuotation();
        //closeLocation();

        Swal.fire({
            icon: "success",
            title: "Location saved",
            timer: 900,
            showConfirmButton: false
        });

        editIndex = -1;
        clearLocationForm();
    }

    function clearLocationForm() {
        editIndex = -1;
        $("#locNo").val(locations.length + 1);
        $("#locCompany,#locOccupancy,#locState,#locDistrict").val("").trigger("change");
        $("#locEQZone").text("-");
        [
            "locBuildingDescription","locPnMDescription","locFFFDescription",
            "locStockDescription","locOtherDescription","locMBDDescription",
            "locFLOPDescription","locMLOPDescription"
        ].forEach(id => set(id, ""));
        [
            "locBuildingAmount","locPnMAmount","locFFFAmount","locStockAmount",
            "locOtherAmount","locMBDAmount","locFLOPAmount","locMLOPAmount",
            "locOdDiscount","locEqDiscount","locStfiDiscount","locMbdDiscount",
            "locMlopDiscount"
        ].forEach(id => set(id, "0"));
        $("#locEqChecked,#locStfiChecked,#locMbdChecked,#locMlopChecked").prop("checked", true);
        recalcLocation();
    }

    function recalculateQuotation() {
        const totalSI = locations.reduce((s, x) => s +
            n(x.BuildingAmount) + n(x.PnMAmount) + n(x.FFFAmount) +
            n(x.StockAmount) + n(x.OtherAmount), 0);

        const fireRate = n($("#lblFireRate").text());
        const od = n($("#txtOdDiscount").val());

        const firePremium = totalSI * fireRate / 1000;
        const discount = firePremium * od / 100;
        const after = firePremium - discount;

        text("lblTotalSumAmount", indian(totalSI));
        text("lblTotalPremium", indian(firePremium));
        text("lbldiscountAmount", indian(discount));
        text("lblRateAfterDisc", rate(fireRate * (1 - od / 100)));
        text("lblPremiumAfterDisc", indian(after));

        let eqAmount = totalSI;
        let stfiAmount = totalSI;
        let mbdAmount = locations.reduce((s, x) => s + n(x.MBDAmount), 0);
        let mlopAmount = locations.reduce((s, x) => s + n(x.MLOPAmount), 0);

        text("lblEqAmount", indian(eqAmount));
        text("lblStfiAmount", indian(stfiAmount));
        text("lblMbdAmount", indian(mbdAmount));
        text("lblMlopAmount", indian(mlopAmount));
        text("lblflopAmount", indian(locations.reduce((s, x) => s + n(x.FLOPAmount), 0)));

        const eqRate = n($("#lblEarthquakeRate").text());
        const stfiRate = n($("#lblStfiRate").text());
        const mbdRate = n($("#lblMbdRate").text());
        const mlopRate = n($("#lblMlopRate").text());

        const eqPrem = $("#chkEarthquake").is(":checked")
            ? eqAmount * eqRate * (1 - n($("#txtEqDiscount").val()) / 100) / 1000 : 0;
        const stfiPrem = $("#chkStfi").is(":checked")
            ? stfiAmount * stfiRate * (1 - n($("#txtStfiDiscount").val()) / 100) / 1000 : 0;
        const mbdPrem = $("#chkMbd").is(":checked")
            ? mbdAmount * mbdRate * (1 - n($("#txtMbdDiscount").val()) / 100) / 1000 : 0;
        const mlopPrem = $("#chkMlop").is(":checked")
            ? mlopAmount * mlopRate * (1 - n($("#TxtMlopDiscount").val()) / 100) / 1000 : 0;

        text("lblEarthquakePremium", indian(eqPrem));
        text("lblStfiPremium", indian(stfiPrem));
        text("lblMbdPremium", indian(mbdPrem));
        text("lblMlopPremium", indian(mlopPrem));

        const net = after + eqPrem + stfiPrem + mbdPrem + mlopPrem;
        const kc = $("#chkKCLoadPremium").is(":checked") ? net * 4 / 100 : 0;
        const gst = (net + kc) * n($("#LblServiceTaxPer").text()) / 100;

        text("lblNetPremium", indian(net));
        text("lblKCLoadPremium", indian(kc));
        text("lblServiceTax", indian(gst));
        text("lblPremiumPayable", indian(net + kc + gst));
    }

    function serializeForSubmit() {
        const addons = [];
        $(".addon-check").each(function () {
            const id = String($(this).data("id"));
            const amount = $(`.addon-amount[data-id="${id}"]`).val() || "";
            addons.push({
                AddonId: parseInt(id, 10),
                Selected: $(this).is(":checked"),
                Amount: amount,
                Rate: n(amount),
                Premium: 0
            });
        });

        const clauses = [];
        $(".clause-check:checked").each(function () {
            clauses.push(String($(this).val()));
        });

        // Rates only exist in labels; post them so the server recalculation uses them.
        const rateFields = {
            FireRate: "#lblFireRate", EqRate: "#lblEarthquakeRate", StfiRate: "#lblStfiRate",
            MbdRate: "#lblMbdRate", MlopRate: "#lblMlopRate", FlopRate: "#lblFlopRate",
            ServiceTaxRate: "#LblServiceTaxPer"
        };
        Object.keys(rateFields).forEach(function (name) {
            let $f = $(`#iarQuotationForm input[type=hidden][name="${name}"]`);
            if (!$f.length) $f = $('<input type="hidden" />').attr("name", name).appendTo("#iarQuotationForm");
            $f.val(n($(rateFields[name]).text()));
        });

        $("#LocationsJson").val(JSON.stringify(locations));
        $("#ClaimsJson").val(JSON.stringify(claims));
        $("#AddonsJson").val(JSON.stringify(addons));
        $("#SelectedClausesJson").val(JSON.stringify(clauses));
        $("#CompanyCodesJson").val(JSON.stringify($("#ddlListedCompanyCode").val() || []));
    }

    function toggleIARSection(id) {
        const el = document.getElementById(id);
        if (!el) return;
        const open = el.style.display !== "none";
        el.style.display = open ? "none" : "block";
    }

    function refreshLayout() {
        const locationIsOpen = $("#locationCard").length > 0
            && $("#locationCard").is(":visible")
            && !$("#locationCard").is(":hidden");

        // The main quotation form is full width by default. Split the page
        // only while the location editor is visible, and restore full width
        // immediately when it is closed.
        $(".iar-layout").toggleClass("side-open", locationIsOpen);
        $("#locationCard").attr("aria-hidden", locationIsOpen ? "true" : "true");
    }

    function openLocation(resetForm = true) {
        // New location (+) starts with a clean form. Edit/Previous/Next must
        // preserve the location values that loadLocation() has just populated.
        if (resetForm) clearLocationForm();
        $("#locationCard").show().addClass("open");
        refreshLayout();
    }

    function closeLocation() {
        $("#locationCard").hide().removeClass("open");
        refreshLayout();
    }

    function previousLocation() {
        if (!locations.length) return;
        const current = parseInt(value("locNo") || "1", 10);
        const next = Math.max(1, current - 1);
        const x = locations.find(y => y.LocationNo === next);
        if (x) loadLocation(x);
    }

    function nextLocation() {
        if (!locations.length) return;
        const current = parseInt(value("locNo") || "1", 10);
        const next = Math.min(locations.length, current + 1);
        const x = locations.find(y => y.LocationNo === next);
        if (x) loadLocation(x);
    }

    /* ---------------- Claim details ---------------- */
    function claimRowHtml(year, c) {
        c = c || {};
        return `<tr data-year="${escapeHtml(year)}">
            <td>${escapeHtml(year)}</td>
            <td><input class="cl-prem" value="${c.Premium_bef_GST ?? 0}" /></td>
            <td><input class="cl-paid" value="${c.ClaimPaid ?? 0}" /></td>
            <td><input class="cl-out" value="${c.ClaimOutstanding ?? 0}" /></td>
            <td><input class="cl-inc" value="${(n(c.ClaimPaid) + n(c.ClaimOutstanding))}" readonly /></td>
            <td><input class="cl-rem claim-remarks" value="${escapeHtml(c.Remarks || "")}" /></td>
        </tr>`;
    }

    function buildClaimRows(company, lob) {
        const $body = $("#claimYearRows").empty();
        claimYears.forEach(function (y) {
            const existing = claims.find(c => c.CompanyName === company && (c.LineOfBusiness || "") === (lob || "") && c.Year === y);
            $body.append(claimRowHtml(y, existing));
        });
    }

    function openClaimDetails() {
        $("#claimMessage").text("");
        $("#txtLineOfBusiness").val("");
        $("#ddlClaimCompanyNameDisplay").val("");
        buildClaimRows("", "");
        $("#claimDetailsCard").show().addClass("open");
        $("#claimDetailsCard")[0].scrollIntoView({ behavior: "smooth", block: "start" });
    }

    function closeClaimDetails() {
        $("#claimDetailsCard").hide().removeClass("open");
    }

    function saveClaimDetails() {
        const company = $("#ddlClaimCompanyNameDisplay").val();
        const lob = ($("#txtLineOfBusiness").val() || "").trim();
        const $msg = $("#claimMessage");

        if (!company) { $msg.text("Please select Company Name."); return; }
        if (!lob) { $msg.text("Please enter Line of Business."); return; }

        // replace every existing row for this company + line of business
        claims = claims.filter(c => !(c.CompanyName === company && (c.LineOfBusiness || "") === lob));

        let added = 0;
        $("#claimYearRows tr").each(function () {
            const $r = $(this);
            const prem = n($r.find(".cl-prem").val());
            const paid = n($r.find(".cl-paid").val());
            const out = n($r.find(".cl-out").val());
            const rem = ($r.find(".cl-rem").val() || "").trim();
            if (!prem && !paid && !out && !rem) return;

            const incurred = paid + out;
            claims.push({
                IAR_Claim_Exp_Id: 0,
                CompanyName: company,
                Year: String($r.data("year")),
                LineOfBusiness: lob,
                Premium_bef_GST: prem,
                ClaimPaid: paid,
                ClaimOutstanding: out,
                Incurred_Claims: incurred,
                Claims_Ratio: prem > 0 ? Math.round(incurred / prem * 10000) / 100 : 0,
                Remarks: rem
            });
            added++;
        });

        if (!added) { $msg.text("Enter at least one year of claim data."); return; }

        $msg.text("");
        renderClaims();
        closeClaimDetails();
        Swal.fire({ icon: "success", title: "Claim saved", timer: 900, showConfirmButton: false });
    }

    function renderClaims() {
        const $body = $("#claimGridBody").empty();
        claims.forEach(function (c, i) {
            $body.append(`<tr>
                <td>${escapeHtml(c.CompanyName)}</td>
                <td>${escapeHtml(c.Year)}</td>
                <td>${escapeHtml(c.LineOfBusiness)}</td>
                <td>${indian(c.Premium_bef_GST)}</td>
                <td>${indian(c.ClaimPaid)}</td>
                <td>${indian(c.ClaimOutstanding)}</td>
                <td>${indian(c.Incurred_Claims)}</td>
                <td>${n(c.Claims_Ratio).toFixed(2)}</td>
                <td>${escapeHtml(c.Remarks)}</td>
                <td>
                    <button type="button" class="grid-action" data-claim-edit="${i}">Edit</button>
                    <button type="button" class="grid-action danger" data-claim-del="${i}">Delete</button>
                </td></tr>`);
        });
        $("#lblClaimGridCount").text(`${claims.length} Claim${claims.length === 1 ? "" : "s"}`);
    }

    function bindClaims() {
        $("#claimGridBody").on("click", "[data-claim-del]", function () {
            claims.splice(parseInt($(this).data("claimDel"), 10), 1);
            renderClaims();
        });

        $("#claimGridBody").on("click", "[data-claim-edit]", function () {
            const c = claims[parseInt($(this).data("claimEdit"), 10)];
            if (!c) return;
            $("#claimMessage").text("");
            $("#ddlClaimCompanyNameDisplay").val(c.CompanyName);
            $("#txtLineOfBusiness").val(c.LineOfBusiness);
            buildClaimRows(c.CompanyName, c.LineOfBusiness);
            $("#claimDetailsCard").show().addClass("open")[0].scrollIntoView({ behavior: "smooth", block: "start" });
        });

        $("#ddlClaimCompanyNameDisplay").on("change", function () {
            buildClaimRows($(this).val(), ($("#txtLineOfBusiness").val() || "").trim());
        });

        $("#claimYearRows").on("input", ".cl-paid,.cl-out", function () {
            const $r = $(this).closest("tr");
            $r.find(".cl-inc").val(n($r.find(".cl-paid").val()) + n($r.find(".cl-out").val()));
        });
    }

    /* ---------------- Toolbar buttons ---------------- */
    function generateSlip() {
        const quoteId = n($("#QuoteId").val());
        const quotationId = n($("#QuotationId").val());
        const productId = n($("#ProductId").val());
        if (quoteId <= 0 || quotationId <= 0) {
            Swal.fire("Generate Slip", "Please save the quotation first before generating the slip.", "warning");
            return;
        }
        // window.location.href = url("slipUrl", "/IAR/GenerateSlip") +
        //     `?quoteId=${quoteId}&quotationId=${quotationId}&productId=${n($("#ProductId").val())}`;
        window.location.href =
            `/IAR/GenerateSlip.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(productId)}`;
    }

    function addToCompare() { window.location.href = url("compareUrl", "/IAR/AddToCompare"); }
    function placementSlip() { window.location.href = url("placementUrl", "/IAR/PlacementSlip"); }

    function escapeHtml(s) {
        return String(s ?? "").replace(/[&<>"']/g, function (m) {
            return ({
                "&":"&amp;","<":"&lt;",">":"&gt;",
                '"':"&quot;","'":"&#039;"
            })[m];
        });
    }


    function restoreSelectedClauses() {
        const data = window.iarInitialModel || {};

        const selectedIds = [
            ...(Array.isArray(data.SelectedClauseIds)
                ? data.SelectedClauseIds : []),
            ...(Array.isArray(data.selectedClauseIds)
                ? data.selectedClauseIds : [])
        ].map(id => String(id).trim());

        $(".clause-check").each(function () {
            const clauseId = String($(this).val() ?? "").trim();
            $(this).prop("checked", selectedIds.includes(clauseId));
        });

        console.log("Saved clause IDs:", selectedIds);
        console.log(
            "Rendered clause IDs:",
            $(".clause-check").map(function () {
                return String($(this).val());
            }).get()
        );
    }

    function populateLookupsFromServer() {
        const data = window.iarInitialModel || {};

        // Restore selected clauses client-side
        // if (Array.isArray(data.SelectedClauseIds) && data.SelectedClauseIds.length) {
        //     data.SelectedClauseIds.forEach(function (id) {
        //         const $c = $(`.clause-check[value="${String(id)}"]`);
        //         if ($c.length) $c.prop("checked", true);
        //     });
        // } hz

// Restore selected clauses after clause checkboxes are rendered.
 restoreSelectedClauses()


        // If server provided locations, normalize them to the shape this client code expects
        if (Array.isArray(data.Locations) && data.Locations.length) {
            locations = data.Locations.map(function (x, i) {
                x = x || {};
                return {
                    LocationNo: n(x.LocationNo ?? x.locationNo ?? (i + 1)),
                    LocationName: x.LocationName ?? x.CompanyName ?? x.Company ?? x.Location ?? "",
                    InsuredName: x.InsuredName ?? "",
                    Address: x.Address ?? "",
                    OccupancyId: x.OccupancyId ?? (x.Occupancy && x.Occupancy.Value) ?? "",
                    Occupancy: x.OccupancyName ?? ((x.Occupancy && (x.Occupancy.Text ?? x.Occupancy)) ?? (x.Occupancy ?? "")),
                    Country: x.Country ?? "1",
                    State: x.State ?? x.state ?? "",
                    StateName: x.StateName ?? x.Statename ?? x.stateName ?? "",
                    District: x.District ?? x.district ?? "",
                    DistrictName: x.DistrictName ?? x.Districtname ?? x.districtName ?? "",
                    EQZone: x.EQZone ?? x.Zone ?? "",

                    BuildingDescription: x.BuildingDescription ?? "",
                    BuildingAmount: n(x.BuildingAmount ?? x.buildingAmount ?? 0),
                    PnMDescription: x.PnMDescription ?? "",
                    PnMAmount: n(x.PnMAmount ?? x.pnMAmount ?? 0),
                    FFFDescription: x.FFFDescription ?? "",
                    FFFAmount: n(x.FFFAmount ?? x.fffAmount ?? 0),
                    StockDescription: x.StockDescription ?? "",
                    StockAmount: n(x.StockAmount ?? x.stockAmount ?? 0),
                    OtherDescription: x.OtherDescription ?? "",
                    OtherAmount: n(x.OtherAmount ?? x.otherAmount ?? 0),
                    MBDDescription: x.MBDDescription ?? "",
                    MBDAmount: n(x.MBDAmount ?? x.mbDAmount ?? 0),
                    FLOPDescription: x.FLOPDescription ?? "",
                    FLOPAmount: n(x.FLOPAmount ?? x.flopAmount ?? 0),
                    MLOPDescription: x.MLOPDescription ?? "",
                    MLOPAmount: n(x.MLOPAmount ?? x.mlopAmount ?? 0),

                    FireRate: n(x.FireRate ?? 0),
                    FirePremium: n(x.FirePremium ?? 0),
                    EqRate: n(x.EqRate ?? 0),
                    EqPremium: n(x.EqPremium ?? 0),
                    StfiRate: n(x.StfiRate ?? 0),
                    StfiPremium: n(x.StfiPremium ?? 0),
                    MbdRate: n(x.MbdRate ?? 0),
                    MbdPremium: n(x.MbdPremium ?? 0),
                    MlopRate: n(x.MlopRate ?? 0),
                    MlopPremium: n(x.MlopPremium ?? 0),

                    NetPremium: n(x.NetPremium ?? 0),

                    OdDiscount: n(x.OdDiscount ?? 0),
                    EqDiscount: n(x.EqDiscount ?? 0),
                    StfiDiscount: n(x.StfiDiscount ?? 0),
                    MbdDiscount: n(x.MbdDiscount ?? 0),
                    MlopDiscount: n(x.MlopDiscount ?? 0),

                    EqChecked: !!x.EqChecked,
                    StfiChecked: !!x.StfiChecked,
                    MbdChecked: !!x.MbdChecked,
                    MlopChecked: !!x.MlopChecked,
                    FlopChecked: !!(x.FlopChecked ?? true)
                };
            });

            // Update UI lists and totals
            renderLocations();
            renderClaims();
            recalculateQuotation();
        }
    }

    function ensureLocationNumbers() {
        const $sel = $("#locNo");
        if (!$sel.length) return;
        $sel.empty();
        for (let i = 1; i <= maxLocations; i++) {
            $sel.append(new Option(String(i), String(i)));
        }
        // Set to next available or clamp to max
        const next = Math.min(Math.max(1, parseInt($sel.val() || locations.length + 1, 10) || (locations.length + 1)), maxLocations);
        $sel.val(String(next));
    }

    function bindIarContactValidation() {
        const email = document.getElementById('Email');
        const mobile = document.getElementById('Mobile');
        const setError = function (id, message) {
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
        };
        const validate = function () {
            const e = String(email?.value || '').trim();
            const m = String(mobile?.value || '').trim();
            const eok = /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(e);
            const mok = /^[6-9]\d{9}$/.test(m);
            setError('Email', eok ? '' : 'Please enter a valid Email Address.');
            setError('Mobile', mok ? '' : 'Please enter a valid 10-digit Mobile Number starting with 6-9.');
            return eok && mok;
        };
        if (email) {
            email.type = 'email';
            email.addEventListener('input', validate);
            email.addEventListener('blur', validate);
        }
        if (mobile) {
            mobile.inputMode = 'numeric';
            mobile.addEventListener('input', function () { this.value = this.value.replace(/\D/g,'').slice(0,10); validate(); });
            mobile.addEventListener('blur', validate);
        }
        window.validateIarContactFields = validate;
    }

    $(function () {
        initSelect2();
        bindIarContactValidation();
        bindEntity();
        bindState();

        $("#txtInceptionDate").on("change blur", function () {
            autoExpiry("txtInceptionDate", "txtExpiryDate");
        });
        $("#txtProposalInception").on("change blur", function () {
            autoExpiry("txtProposalInception", "txtProposalExpiry");
        });

        // Match CGL: use native browser date pickers (input[type="date"]).
        // Native date values remain in yyyy-MM-dd format; do not reformat them.

        $("#iarQuotationForm").on("submit", function (e) {
            if (typeof window.validateIarContactFields === 'function' && !window.validateIarContactFields()) {
                e.preventDefault();
                if (window.Swal) Swal.fire({icon:'warning', title:'Validation', text:'Please correct Email Address and Mobile Number.'});
                return false;
            }
            serializeForSubmit();
        });

        $("#locBuildingAmount,#locPnMAmount,#locFFFAmount,#locStockAmount,#locOtherAmount,#locMBDAmount,#locFLOPAmount,#locMLOPAmount,#locOdDiscount,#locEqDiscount,#locStfiDiscount,#locMbdDiscount,#locMlopDiscount")
            .on("input change", recalcLocation);

        $("#txtOdDiscount,#txtEqDiscount,#txtStfiDiscount,#txtMbdDiscount,#TxtMlopDiscount,#chkEarthquake,#chkStfi,#chkMbd,#chkMlop,#chkKCLoadPremium")
            .on("input change", recalculateQuotation);

        bindClaims();

        // sync insured name / company dropdowns from any pre-selected company codes (edit mode)
        if (($("#ddlListedCompanyCode").val() || []).length) {
            $("#ddlListedCompanyCode").trigger("change");
        }

        renderLocations();
        renderClaims();
        recalculateQuotation();
        clearLocationForm();
        // Ensure Location No select contains 1..25 on initial load and select default
        ensureLocationNumbers();
        // Update top location count badge immediately. Show at least '1 of 25' when no locations saved.
        const displayCount = Math.max(1, locations.length);
        $("#lblLocationCountTop").text(`${displayCount} of ${maxLocations}`);
        // Requested UX: open the location editor by default on initial page load.
        // The quotation form moves to the left and location editor appears on the right.
        // closeLocation() restores the full-width quotation form when the user closes it.
        openLocation(false);
    });

    window.openLocation = openLocation;
    window.closeLocation = closeLocation;
    window.saveLocation = saveLocation;
    window.clearLocationForm = clearLocationForm;
    window.toggleIARSection = toggleIARSection;
    window.openClaimDetails = openClaimDetails;
    window.closeClaimDetails = closeClaimDetails;
    window.saveClaimDetails = saveClaimDetails;
    window.previousLocation = previousLocation;
    window.nextLocation = nextLocation;
    window.generateSlip = generateSlip;
    window.addToCompare = addToCompare;
    window.placementSlip = placementSlip;

    // Export the live browser state for the HTML bootstrap save handler.
    // This keeps newly added/edited locations and claims in sync with the API payload.
    window.serializeIarForApi = function () {
        serializeForSubmit();
        window.iarInitialModel = window.iarInitialModel || {};
        window.iarInitialModel.Locations = locations.slice();
        window.iarInitialModel.Claims = claims.slice();
        window.iarInitialModel.CompanyCodes = $("#ddlListedCompanyCode").val() || [];
        window.iarInitialModel.Addons = [];
        $(".addon-check").each(function () {
            const id = Number($(this).data("id") || 0);
            window.iarInitialModel.Addons.push({
                AddonId: id, Selected: $(this).is(":checked"),
                Amount: $(this).closest(".addon-row").find(".addon-amount").val() || "",
                Rate: 0, Premium: 0
            });
        });
        window.iarInitialModel.SelectedClauseIds = $(".clause-check:checked").map(function(){ return String($(this).val()); }).get();
        return window.iarInitialModel;
    };

    window.getIarClientState = function () {
        return window.serializeIarForApi();
    };
    window.enrichIarLocationDisplayNames = enrichLocationDisplayNames;
})(jQuery);
