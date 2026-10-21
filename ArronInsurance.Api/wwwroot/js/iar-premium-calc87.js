(function ($) {
    "use strict";

    const maxLocations = 25;
    let locations = Array.isArray(window.iarInitialModel?.Locations)
        ? window.iarInitialModel.Locations
        : [];
    let editIndex = -1;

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

        const p = raw.match(/^(\d{1,2})\/(\d{1,2})\/(\d{4})$/);
        if (!p) return;

        const d = new Date(Date.UTC(
            parseInt(p[3], 10),
            parseInt(p[2], 10) - 1,
            parseInt(p[1], 10)
        ));
        d.setUTCDate(d.getUTCDate() + 364);

        const dd = String(d.getUTCDate()).padStart(2, "0");
        const mm = String(d.getUTCMonth() + 1).padStart(2, "0");
        set(toId, `${dd}/${mm}/${d.getUTCFullYear()}`);
    }

    function loadCompanyCodes(entityId, clearSelection) {
        const $company = $("#ddlListedCompanyCode");
        const url = $("#ddlListedEntityMaster").data("company-code-url") || "/IAR/CompanyCodes";
        const initialCodes = Array.isArray(window.iarInitialModel?.CompanyCodes)
            ? window.iarInitialModel.CompanyCodes.map(String)
            : [];

        if (!entityId || String(entityId) === "0") {
            $company.empty().trigger("change");
            $("#SelectedCompanyCodes").val("");
            $("#txtClientName").val("");
            syncLocationCompanyOptions([]);
            return;
        }

        // Entity changed by the user: old company-code selections belong to
        // the previous entity and must not be carried forward.
        if (clearSelection) {
            $company.empty();
        }

        $.getJSON(url, { entityId: entityId })
            .done(function (rows) {
                $company.empty();

                if (!Array.isArray(rows) || rows.length === 0) {
                    $company.trigger("change");
                    $("#SelectedCompanyCodes").val("");
                    $("#txtClientName").val("");
                    syncLocationCompanyOptions([]);
                    return;
                }

                rows.forEach(function (x) {
                    const code = String(x.value ?? "");
                    const selected = !clearSelection && initialCodes.includes(code);
                    $company.append(new Option(x.text ?? code, code, selected, selected));
                });

                $company.trigger("change");
            })
            .fail(function (xhr) {
                console.error("Unable to load Company Codes.", xhr.status, xhr.responseText);
                if (clearSelection) {
                    $company.empty().trigger("change");
                    $("#SelectedCompanyCodes").val("");
                    $("#txtClientName").val("");
                    syncLocationCompanyOptions([]);
                }
            });
    }

    function bindEntity() {
        const $entity = $("#ddlListedEntityMaster");
        const $company = $("#ddlListedCompanyCode");

        $entity.on("change", function () {
            loadCompanyCodes($(this).val(), true);
        });

        $company.on("change", function () {
            const selected = $(this).val() || [];
            $("#SelectedCompanyCodes").val(selected.join(", "));

            const names = [];
            $(this).find("option:selected").each(function () {
                names.push($(this).text().replace(/\s*\([^)]*\)\s*$/, "").trim());
            });

            $("#txtClientName").val(names.join(", "));
            $("#EntityName").val($entity.find("option:selected").text() || "");
            syncLocationCompanyOptions(names);
        });

        // Edit/new-page initialization. If the server already supplied the
        // company-code options, keep them. Otherwise load them from the API.
        const currentEntity = $entity.val();
        const hasCompanyOptions = $company.find("option").length > 0;

        if (currentEntity && currentEntity !== "0") {
            if (hasCompanyOptions) {
                $company.trigger("change");
            } else {
                loadCompanyCodes(currentEntity, false);
            }
        }
    }

    function syncLocationCompanyOptions(names) {
        const $select = $("#locCompany");
        const current = $select.val();
        $select.empty().append(new Option("Select", ""));

        (names || []).forEach(function (name) {
            $select.append(new Option(name, name));
        });

        if (current) $select.val(current).trigger("change");
    }

    function bindState() {
        $("#locState").on("change", function () {
            const stateId = $(this).val();
            $("#locDistrict").empty().append(new Option("Select Data", ""));

            if (!stateId) return;

            $.getJSON("/IAR/Districts", { stateId: stateId })
                .done(function (rows) {
                    rows.forEach(function (x) {
                        $("#locDistrict").append(new Option(x.text, x.value));
                    });
                    $("#locDistrict").trigger("change");
                });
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

        $.getJSON("/IAR/LocationRates", {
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
            District: value("locDistrict") || "",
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

    function loadLocation(x) {
        editIndex = locations.findIndex(y => y.LocationNo === x.LocationNo);

        set("locNo", x.LocationNo);
        set("locCompany", x.LocationName);
        set("locOccupancy", x.OccupancyId);
        set("locState", x.State);

        $("#locState").trigger("change");
        setTimeout(function () {
            set("locDistrict", x.District);
            $("#locDistrict").trigger("change");
        }, 250);

        text("locEQZone", x.EQZone || "-");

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
        openLocation();
    }

    function renderLocations() {
        const $body = $("#locationGridBody").empty();

        locations.sort((a, b) => a.LocationNo - b.LocationNo);

        locations.forEach(function (x, index) {
            $body.append(`
                <tr>
                    <td>${x.LocationNo}</td>
                    <td>${escapeHtml(x.LocationName)}</td>
                    <td>${escapeHtml(x.Occupancy)}</td>
                    <td>${escapeHtml(x.State)}</td>
                    <td>${escapeHtml(x.District)}</td>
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
        closeLocation();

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
                Amount: amount
            });
        });

        const clauses = [];
        $(".clause-check:checked").each(function () {
            clauses.push(String($(this).val()));
        });

        const model = {
            Locations: locations,
            Addons: addons,
            SelectedClauseIds: clauses,
            FireRate: n($("#lblFireRate").text()),
            OdDiscount: n($("#txtOdDiscount").val()),
            EqRate: n($("#lblEarthquakeRate").text()),
            EqDiscount: n($("#txtEqDiscount").val()),
            StfiRate: n($("#lblStfiRate").text()),
            StfiDiscount: n($("#txtStfiDiscount").val()),
            MbdRate: n($("#lblMbdRate").text()),
            MbdDiscount: n($("#txtMbdDiscount").val()),
            MlopRate: n($("#lblMlopRate").text()),
            MlopDiscount: n($("#TxtMlopDiscount").val())
        };

        $("#LocationsJson").val(JSON.stringify(locations));
    }

    function toggleIARSection(id) {
        const el = document.getElementById(id);
        if (!el) return;
        const open = el.style.display !== "none";
        el.style.display = open ? "none" : "block";
    }

    function openLocation() {
        clearLocationForm();
        $("#locationCard").show().addClass("open");
    }

    function closeLocation() {
        $("#locationCard").hide().removeClass("open");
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

    let claims = Array.isArray(window.iarInitialModel?.Claims)
        ? window.iarInitialModel.Claims
        : [];

    function prop(o, camel, pascal) {
        if (!o) return "";
        return o[camel] ?? o[pascal] ?? "";
    }

    function claimCompanyOptions() {
        const names = [];
        $("#ddlListedCompanyCode option:selected").each(function () {
            const name = $(this).text().replace(/\s*\([^)]*\)\s*$/, "").trim();
            if (name && !names.includes(name)) names.push(name);
        });
        if (!names.length && $("#txtClientName").val()) {
            $("#txtClientName").val().split(",").map(x => x.trim()).filter(Boolean).forEach(x => {
                if (!names.includes(x)) names.push(x);
            });
        }
        return names;
    }

    function renderClaimCompanyOptions(selected) {
        const $c = $("#ddlClaimCompanyNameDisplay");
        const names = claimCompanyOptions();
        const current = selected || $c.val() || "";
        $c.empty().append(new Option("Select", ""));
        names.forEach(function (name) {
            $c.append(new Option(name, name, false, name === current));
        });
        if ($c.hasClass("select2-hidden-accessible")) $c.trigger("change.select2");
    }

    function renderClaimYearRows(existingRows) {
        const years = Array.isArray(window.iarInitialModel?.ClaimYears)
            ? window.iarInitialModel.ClaimYears
            : [];
        const map = {};
        (existingRows || []).forEach(function (r) { map[prop(r,"year","Year")] = r; });

        const html = years.map(function (year) {
            const r = map[year] || {};
            const premium = prop(r,"premium_bef_GST","Premium_bef_GST") || prop(r,"premium","Premium");
            const paid = prop(r,"claimPaid","ClaimPaid") || prop(r,"claimpaid","claimpaid");
            const outstanding = prop(r,"claimOutstanding","ClaimOutstanding") || prop(r,"claimoutstanding","claimoutstanding");
            const incurred = prop(r,"incurred_Claims","Incurred_Claims") || prop(r,"incurred","incurred");
            const remarks = prop(r,"remarks","Remarks");
            return `<tr>
                <td>${escapeHtml(year)}</td>
                <td><input class="claim-input" data-year="${escapeHtml(year)}" data-col="premium" value="${escapeHtml(premium)}" inputmode="decimal"></td>
                <td><input class="claim-input" data-year="${escapeHtml(year)}" data-col="claimpaid" value="${escapeHtml(paid)}" inputmode="decimal"></td>
                <td><input class="claim-input" data-year="${escapeHtml(year)}" data-col="claimoutstanding" value="${escapeHtml(outstanding)}" inputmode="decimal"></td>
                <td><input class="claim-input claim-incurred" data-year="${escapeHtml(year)}" data-col="incurred" value="${escapeHtml(incurred)}" readonly></td>
                <td><input class="claim-input" data-year="${escapeHtml(year)}" data-col="remarks" value="${escapeHtml(remarks)}"></td>
            </tr>`;
        }).join("");

        $("#claimYearRows").html(html || `<tr><td colspan="6">No claim years configured.</td></tr>`);

        $("#claimYearRows input[data-col='claimpaid'], #claimYearRows input[data-col='claimoutstanding']")
            .off("input.claim")
            .on("input.claim", function () { recalcClaimRow($(this).data("year")); });

        years.forEach(y => recalcClaimRow(y));
    }

    function recalcClaimRow(year) {
        const $p = $(`#claimYearRows input[data-year="${CSS.escape(String(year))}"][data-col="premium"]`);
        const $paid = $(`#claimYearRows input[data-year="${CSS.escape(String(year))}"][data-col="claimpaid"]`);
        const $out = $(`#claimYearRows input[data-year="${CSS.escape(String(year))}"][data-col="claimoutstanding"]`);
        const $inc = $(`#claimYearRows input[data-year="${CSS.escape(String(year))}"][data-col="incurred"]`);
        const incurred = n($paid.val()) + n($out.val());
        $inc.val(incurred.toFixed(2));
    }

    function openClaimDetails() {
        renderClaimCompanyOptions();
        renderClaimYearRows([]);
        $("#claimDetailsCard").show().addClass("open");
        document.getElementById("claimDetailsCard")?.scrollIntoView({ behavior: "smooth", block: "start" });
    }

    function saveClaimDetails() {
        const company = $("#ddlClaimCompanyNameDisplay").val() || "";
        const lob = $("#txtLineOfBusiness").val() || "";
        if (!company) {
            Swal.fire("Validation", "Please select Company Name.", "warning");
            return;
        }

        const rows = [];
        $("#claimYearRows tr").each(function () {
            const $tr = $(this);
            const year = $tr.find("input[data-col='premium']").data("year");
            if (!year) return;
            const premium = n($tr.find("input[data-col='premium']").val());
            const paid = n($tr.find("input[data-col='claimpaid']").val());
            const outstanding = n($tr.find("input[data-col='claimoutstanding']").val());
            const incurred = paid + outstanding;
            const remarks = $tr.find("input[data-col='remarks']").val() || "";
            if (premium || paid || outstanding || remarks) {
                rows.push({
                    IAR_Claim_Exp_Id: 0,
                    CompanyName: company,
                    Year: String(year),
                    LineOfBusiness: lob,
                    Premium_bef_GST: premium,
                    ClaimPaid: paid,
                    ClaimOutstanding: outstanding,
                    Incurred_Claims: incurred,
                    Claims_Ratio: premium > 0 ? +(incurred / premium * 100).toFixed(2) : 0,
                    Remarks: remarks
                });
            }
        });

        if (!rows.length) {
            Swal.fire("Validation", "Please enter Premium, Claims Paid or Outstanding Claims for at least one year.", "warning");
            return;
        }

        rows.forEach(function (r) {
            const idx = claims.findIndex(x =>
                String(prop(x,"companyName","CompanyName")).toLowerCase() === company.toLowerCase() &&
                String(prop(x,"year","Year")) === r.Year);
            if (idx >= 0) claims[idx] = r; else claims.push(r);
        });

        renderClaimGrid();
        $("#ClaimsJson").val(JSON.stringify(claims));
        $("#claimDetailsCard").hide().removeClass("open");
        $("#claimMessage").text(`${rows.length} claim year row(s) saved.`);
    }

    function renderClaimGrid() {
        const $body = $("#claimGridBody");
        $body.empty();
        claims.slice().sort((a,b) =>
            String(prop(a,"companyName","CompanyName")).localeCompare(String(prop(b,"companyName","CompanyName"))) ||
            String(prop(a,"year","Year")).localeCompare(String(prop(b,"year","Year")))
        ).forEach(function (r, i) {
            $body.append(`<tr>
                <td>${escapeHtml(prop(r,"companyName","CompanyName"))}</td>
                <td>${escapeHtml(prop(r,"year","Year"))}</td>
                <td>${escapeHtml(prop(r,"lineOfBusiness","LineOfBusiness"))}</td>
                <td>${indian(prop(r,"premium_bef_GST","Premium_bef_GST"))}</td>
                <td>${indian(prop(r,"claimPaid","ClaimPaid"))}</td>
                <td>${indian(prop(r,"claimOutstanding","ClaimOutstanding"))}</td>
                <td>${indian(prop(r,"incurred_Claims","Incurred_Claims"))}</td>
                <td>${n(prop(r,"claims_Ratio","Claims_Ratio")).toFixed(2)}%</td>
                <td>${escapeHtml(prop(r,"remarks","Remarks"))}</td>
                <td><button type="button" class="iar-btn btn-red claim-delete" data-index="${i}">Delete</button></td>
            </tr>`);
        });
        $("#lblClaimGridCount").text(`${claims.length} Claim${claims.length === 1 ? "" : "s"}`);
        $("#ClaimsJson").val(JSON.stringify(claims));
    }


    function generateSlip() {
        Swal.fire("Generate Slip", "Connect your existing GenerateSlip MVC action here.", "info");
    }

    function addToCompare() {
        Swal.fire("Add To Compare", "Connect your existing compare action here.", "info");
    }

    function placementSlip() {
        Swal.fire("Placement Slip", "Connect your existing placement-slip action here.", "info");
    }

    function escapeHtml(s) {
        return String(s ?? "").replace(/[&<>"']/g, function (m) {
            return ({
                "&":"&amp;","<":"&lt;",">":"&gt;",
                '"':"&quot;","'":"&#039;"
            })[m];
        });
    }

    $(function () {
        initSelect2();
        bindEntity();
        bindState();

        $("#txtInceptionDate").on("change blur", function () {
            autoExpiry("txtInceptionDate", "txtExpiryDate");
        });
        $("#txtProposalInception").on("change blur", function () {
            autoExpiry("txtProposalInception", "txtProposalExpiry");
        });

        $(".date-iar").on("input", function () {
            let digits = this.value.replace(/\D/g, "").slice(0, 8);
            if (digits.length > 4)
                this.value = digits.slice(0,2)+"/"+digits.slice(2,4)+"/"+digits.slice(4);
            else if (digits.length > 2)
                this.value = digits.slice(0,2)+"/"+digits.slice(2);
            else
                this.value = digits;
        });

        $("#iarQuotationForm").on("submit", function () {
            serializeForSubmit();
        });

        $("#locBuildingAmount,#locPnMAmount,#locFFFAmount,#locStockAmount,#locOtherAmount,#locMBDAmount,#locFLOPAmount,#locMLOPAmount,#locOdDiscount,#locEqDiscount,#locStfiDiscount,#locMbdDiscount,#locMlopDiscount")
            .on("input change", recalcLocation);

        $("#txtOdDiscount,#txtEqDiscount,#txtStfiDiscount,#txtMbdDiscount,#TxtMlopDiscount,#chkEarthquake,#chkStfi,#chkMbd,#chkMlop,#chkKCLoadPremium")
            .on("input change", recalculateQuotation);

        renderLocations();
        renderClaimGrid();
        recalculateQuotation();
        clearLocationForm();

        $(document).on("click", ".claim-delete", function () {
            const visibleIndex = parseInt($(this).data("index"), 10);
            const ordered = claims.slice().sort((a,b) =>
                String(prop(a,"companyName","CompanyName")).localeCompare(String(prop(b,"companyName","CompanyName"))) ||
                String(prop(a,"year","Year")).localeCompare(String(prop(b,"year","Year")))
            );
            const target = ordered[visibleIndex];
            const idx = claims.indexOf(target);
            if (idx >= 0) claims.splice(idx, 1);
            renderClaimGrid();
        });
    });

    window.openLocation = openLocation;
    window.closeLocation = closeLocation;
    window.saveLocation = saveLocation;
    window.clearLocationForm = clearLocationForm;
    window.toggleIARSection = toggleIARSection;
    window.openClaimDetails = openClaimDetails;
    window.previousLocation = previousLocation;
    window.nextLocation = nextLocation;
    window.generateSlip = generateSlip;
    window.addToCompare = addToCompare;
    window.placementSlip = placementSlip;
})(jQuery);
