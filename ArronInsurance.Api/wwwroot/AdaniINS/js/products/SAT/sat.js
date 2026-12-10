
// SAT (Stand-Alone Terrorism) dynamic rendering for the Insurance Company Portal.
// Follows the IAR / PEEI modules: same rfqView page, same response API, same Yes/No + remark flow.
// Reuses the IAR element IDs inside #rfqView (iarRows, iarClausesRows, annexureRows, claimsSections ...).
// SAT has no add-ons or special conditions (their sections are hidden by registry.js) and no
// insurer premium calculator: the insurer enters Premium incl. GST and Capacity in the footer.
window.ProductSAT = {
    async render(record, detail, allClauses) {
        this.currentRecord = record;
        const U = PortalUtils;

        if (!detail) {
            throw new Error("SAT quotation details are not available.");
        }

        const displayValue = (value) => {
            if (value === null || value === undefined || value === "") return "-";
            if (Array.isArray(value)) {
                return value.length ? value.map(x => displayValue(x)).join(", ") : "-";
            }
            return String(value);
        };

        const multi = (value) => U.esc(displayValue(value)).replace(/\r?\n/g, "<br>");

        const formatDate = (value) => {
            if (!value) return "";
            const [year, month, day] = String(value).slice(0, 10).split("-").map(Number);
            if (!year || !month || !day) return String(value);

            return new Date(Date.UTC(year, month - 1, day)).toLocaleDateString("en-GB", {
                day: "2-digit",
                month: "short",
                year: "numeric",
                timeZone: "UTC"
            }).replace(/ /g, "-");
        };

        const formatAmount = (value) => {
            const amount = Number(value);

            return Number.isFinite(amount)
                ? new Intl.NumberFormat("en-IN", {
                    maximumFractionDigits: 0
                }).format(amount)
                : "-";
        };

        const policyPeriod = detail.periodFrom && detail.periodTo
            ? `${formatDate(detail.periodFrom)} to ${formatDate(detail.periodTo)}`
            : (record.period || "");

        // Header strip
        const setText = (id, text) => {
            const el = document.getElementById(id);
            if (el) el.textContent = text;
        };

        setText("rfqNo", detail.quoteNumber || record.quoteNumber || "-");
        setText("customerName", detail.insuredName || record.customer || "-");
        setText("iarPolicyPeriod", policyPeriod || "-");

        this.responseItems = [];

        // 1. SAT RFQ details
        const items = [
            ["1", "Name of Insured", detail.insuredName],
            ["2", "Address of Insured", detail.insuredAddress],
            ["3", "Period of Insurance", policyPeriod],
            ["4", "Risk Location", detail.riskLocation || "Various as per Annexure"],
            ["5", "Occupancy", detail.occupancy || "Various as per Annexure"],
            ["6", "Interest", detail.interest],
            ["7", "Sum Insured (Rs.)", formatAmount(detail.sumInsured)],
            ["8", "Loss Limit", detail.lossLimit],
            ["9", "Deductible(s)", detail.deductibles],
            ["10", "Claim History", detail.claimHistory || "NIL"]
        ];

        document.getElementById("iarRows").innerHTML =
            items.map(x => `
                <tr>
                    <td class="num">${x[0]}</td>
                    <td class="particular">${U.esc(x[1])}</td>
                    <td>${multi(x[2])}</td>
                </tr>
            `).join("");

        document.getElementById("iarAddonsRows").innerHTML = "";
        document.getElementById("iarSpecialConditions").innerHTML = "";

        // 2. Clauses required
        const selectedIds = new Set(
            String(detail.clausesRequired ?? "")
                .split(",")
                .map(x => x.trim())
                .filter(Boolean)
        );

        const clauses = (Array.isArray(allClauses) ? allClauses : [])
            .filter(c => selectedIds.has(String(c.clauseId ?? c.ClauseId)))
            .map(c => c.clauseName ?? c.ClauseName ?? "");

        this.responseItems.push(...clauses.map((clause, i) => ({
            inputName: "satClause",
            index: i,
            sectionCode: "SAT_CLAUSE",
            itemKey: `CLAUSE_${i + 1}`,
            itemDescription: displayValue(clause)
        })));

        document.getElementById("iarClausesRows").innerHTML =
            clauses.map((clause, i) => `
                <tr>
                    <td class="num">${i + 1}</td>
                    <td>${multi(clause)}</td>
                    ${U.responseCells("satClause", i)}
                </tr>
            `).join("") ||
            `<tr><td colspan="4">No Clauses required.</td></tr>`;

        // 3. Notes
        document.getElementById("iarNotes").innerHTML = detail.notes
            ? `<div>${multi(detail.notes)}</div>`
            : "-";

        // 4. Annexure
        const annexure = [...(detail.annexureRows || [])]
            .sort((a, b) => Number(a.serialNo) - Number(b.serialNo));

        this.hideAnnexureTable();
        this.renderPremiumSummary(detail, annexure);

        // 5. Claims experience
        document.getElementById("claimsSections").innerHTML =
            `<div class="panel-card">
                <strong>Claim History:</strong>
                ${multi(detail.claimHistory || "NIL")}
            </div>`;

        // 6. Response footer
        this.ensureFooter();

        ["premiumInclGst", "bagicCapacity", "overallRemark"].forEach(id => {
            const el = document.getElementById(id);
            if (el) el.value = "";
        });

        await this.loadSavedResponse(record.assignmentId);

        document.getElementById("iarSubmitResponseBtn").onclick =
            () => this.submitResponse();
    },

    // ---------- Sum Insured & Premium ----------
    // GST Amount = Sum Insured x GST % / 100
    // Premium Amount = Sum Insured + GST Amount

    renderPremiumSummary(detail, annexure) {
        const host = document.getElementById("iarPremiumSummary");
        if (!host) return;

        const n = value => {
            if (value === null || value === undefined || value === "") {
                return NaN;
            }

            const parsed = Number(String(value).replace(/,/g, ""));
            return Number.isFinite(parsed) ? parsed : NaN;
        };

        const money = value => (Number.isFinite(value) ? value : 0)
            .toLocaleString("en-IN", {
                minimumFractionDigits: 2,
                maximumFractionDigits: 2
            });

        const annexureTotal = (annexure || []).reduce(
            (sum, x) =>
                sum +
                (n(x.materialDamage) || 0) +
                (n(x.businessInterruption) || 0),
            0
        );

        const savedSI = n(detail.sumInsured ?? detail.SumInsured);

        const sumInsured =
            Number.isFinite(savedSI) && savedSI > 0
                ? savedSI
                : annexureTotal;

        const savedGstPct = n(detail.gstPercent ?? detail.GstPercent);

        const gstPercent =
            Number.isFinite(savedGstPct)
                ? savedGstPct
                : 18;

        const savedGstAmt = n(detail.gstAmount ?? detail.GstAmount);

        const gstAmount =
            Number.isFinite(savedGstAmt)
                ? savedGstAmt
                : (sumInsured * gstPercent) / 100;

        const savedPremium = n(detail.premiumWithGst ?? detail.PremiumWithGst);

        const premiumWithGst =
            Number.isFinite(savedPremium) && savedPremium > 0
                ? savedPremium
                : sumInsured + gstAmount;

        const label =
            "display:block;margin:0 0 5px;font-size:13px;font-weight:700;color:#1f2937;";

        const box =
            "background:#f1f5f9;border:1px solid #d5dbe5;border-radius:6px;padding:10px 12px;font-size:14px;color:#1f2937;min-height:40px;";

        const inputStyle =
            "width:100%;box-sizing:border-box;background:#fff;border:1px solid #cbd5e1;border-radius:6px;padding:10px 12px;font-size:14px;color:#1f2937;min-height:40px;";

        const field = "margin-bottom:12px;";

        this.satSumInsured = sumInsured;
        this.satGstPercent = gstPercent;
        this.satGstAmount = gstAmount;
        this.satPremiumWithGst = premiumWithGst;

        host.innerHTML = `
          <div class="section-title">Sum Insured &amp; Premium</div>

          <div style="padding:6px 4px 0;">

            <div style="${field}">
              <label style="${label}">
                Sum Insured (auto &mdash; sum of Annexure)
              </label>
              <div style="${box}">
                ${money(sumInsured)}
              </div>
            </div>

            <div style="display:grid;grid-template-columns:1fr 1fr;gap:14px;">

              <div style="${field}">
                <label for="satGstPercent" style="${label}">
                    GST (%)
                </label>
                <input
                    id="satGstPercent"
                    type="number"
                    min="0"
                    step="0.01"
                    value="${gstPercent}"
                    style="${inputStyle}"
                />
              </div>

              <div style="${field}">
                <label for="satGstAmount" style="${label}">
                    GST Amount
                </label>
                <input
                    id="satGstAmount"
                    type="number"
                    min="0"
                    step="0.01"
                    value="${gstAmount.toFixed(2)}"
                    style="${inputStyle}"
                    disabled
                />
              </div>
            </div>

            <div style="${field}">
              <label style="${label}">
                Premium Amount (incl. GST)
              </label>
              <div
                id="satPremiumWithGst"
                style="${box}font-weight:700;"
              >
                ${money(premiumWithGst)}
              </div>
            </div>

          </div>`;

        const gstPercentInput =
            document.getElementById("satGstPercent");

        const gstAmountInput =
            document.getElementById("satGstAmount");

        const premiumOutput =
            document.getElementById("satPremiumWithGst");

        const updatePremium = () => {
            const amount = Number(gstAmountInput.value);

            const safeAmount =
                Number.isFinite(amount) && amount >= 0
                    ? amount
                    : 0;

            this.satGstAmount = safeAmount;
            this.satPremiumWithGst = sumInsured + safeAmount;

            premiumOutput.textContent =
                money(this.satPremiumWithGst);
        };

        // GST percentage changes: automatically calculate GST Amount.
        gstPercentInput.addEventListener("input", () => {
            const percent = Number(gstPercentInput.value);

            if (!Number.isFinite(percent) || percent < 0) return;

            this.satGstPercent = percent;

            gstAmountInput.value =
                ((sumInsured * percent) / 100).toFixed(2);

            updatePremium();
        });

        // Manual GST Amount changes: update Premium Amount.
        gstAmountInput.addEventListener("input", updatePremium);
    },

    // ---------- Hide / show shared Annexure table ----------

    hideAnnexureTable() {
        const panel = document.getElementById("annexure");
        const table = document.getElementById("annexureTable");

        if (!panel || !table) return;

        table.querySelector("thead").innerHTML = "";
        document.getElementById("annexureRows").innerHTML = "";
        document.getElementById("annexureFoot")?.replaceChildren();

        [
            panel.querySelector(":scope > .section-title"),
            panel.querySelector(":scope > .table-wrap")
        ]
            .filter(Boolean)
            .forEach(el => {
                el.dataset.satHidden = "1";
                el.style.display = "none";
            });

        this._annexObserver?.disconnect();

        this._annexObserver = new MutationObserver(
            () => this.showAnnexureTable()
        );

        this._annexObserver.observe(table, {
            childList: true,
            subtree: true
        });
    },

    showAnnexureTable() {
        this._annexObserver?.disconnect();
        this._annexObserver = null;

        document.querySelectorAll("#annexure [data-sat-hidden]")
            .forEach(el => {
                el.style.display = "";
                delete el.dataset.satHidden;
            });
    },

    // ---------- Response footer ----------

    ensureFooter() {
        if (document.getElementById("iarResponseFooter")) return;

        const footer = document.createElement("section");
        footer.id = "iarResponseFooter";
        footer.className = "response-footer";

        footer.innerHTML = `
            <div class="response-extra-fields"
                 style="display:grid; grid-template-columns:1fr 1fr; gap:15px; margin-bottom:15px;">

                <div>
                    <label for="premiumInclGst">Premium incl. GST</label>
                    <input
                        type="text"
                        id="premiumInclGst"
                        placeholder="Enter Premium incl. GST"
                    />
                </div>

                <div>
                    <label for="bagicCapacity">BAGIC Capacity</label>
                    <input
                        type="text"
                        id="bagicCapacity"
                        placeholder="Enter BAGIC Capacity"
                    />
                </div>

            </div><br>

            <div class="overall-remark">
                <label for="overallRemark">
                    Overall Remark by Insurance Company (Optional)
                </label>
                <textarea
                    id="overallRemark"
                    rows="3"
                    placeholder="Enter overall remark (optional)..."
                ></textarea>
            </div>

            <div class="action-row">
                <button
                    id="iarSubmitResponseBtn"
                    class="btn primary"
                    type="button"
                >
                    Submit Response
                </button>
            </div>
        `;

        const claimsPanel = document.getElementById("claims");

        if (claimsPanel) {
            claimsPanel.insertAdjacentElement("afterend", footer);
        } else {
            document.getElementById("rfqView")?.appendChild(footer);
        }
    },

    // ---------- Save SAT response and GST ----------

    async submitResponse() {
        const record = this.currentRecord;

        if (!record?.assignmentId || Number(record.assignmentId) <= 0) {
            PortalUtils.showMessage(
                "Assignment ID is missing. Please reload the RFQ."
            );
            return;
        }

        // Read the actual textbox values at submit time.
        const gstPercentInput =
            document.getElementById("satGstPercent");

        const gstAmountInput =
            document.getElementById("satGstAmount");

        const gstPercent = Number(gstPercentInput?.value);
        const gstAmount = Number(gstAmountInput?.value);
        const sumInsured = Number(this.satSumInsured) || 0;

        if (
            !gstPercentInput ||
            !gstAmountInput ||
            !Number.isFinite(gstPercent) ||
            gstPercent < 0 ||
            !Number.isFinite(gstAmount) ||
            gstAmount < 0
        ) {
            PortalUtils.showMessage(
                "Please enter valid GST percentage and GST amount."
            );
            return;
        }

        // Calculate the premium using the actual GST Amount textbox value.
        const premiumWithGst = sumInsured + gstAmount;

        this.satGstPercent = gstPercent;
        this.satGstAmount = gstAmount;
        this.satPremiumWithGst = premiumWithGst;

        const premiumOutput =
            document.getElementById("satPremiumWithGst");

        if (premiumOutput) {
            premiumOutput.textContent =
                premiumWithGst.toLocaleString("en-IN", {
                    minimumFractionDigits: 2,
                    maximumFractionDigits: 2
                });
        }

        const details = (this.responseItems || []).map(item => {
            const agreed = document.querySelector(
                `input[name="${item.inputName}_agreed_${item.index}"]:checked`
            )?.value;

            const remark = document.querySelector(
                `input[name="${item.inputName}_remark_${item.index}"]`
            )?.value?.trim() || "";

            return {
                sectionCode: item.sectionCode,
                itemKey: item.itemKey,
                itemDescription: item.itemDescription,
                agreed: agreed === "Yes",
                remark: remark
            };
        });

        // All GST fields are sent through the existing response API.
        const payload = {
            details: details,

            fields: [
                {
                    fieldCode: "PREMIUM_INCL_GST",
                    fieldValue:
                        document.getElementById("premiumInclGst")?.value?.trim() || ""
                },
                {
                    fieldCode: "BAGIC_CAPACITY",
                    fieldValue:
                        document.getElementById("bagicCapacity")?.value?.trim() || ""
                },
                {
                    fieldCode: "SAT_GST_PERCENT",
                    fieldValue: gstPercent.toFixed(2)
                },
                {
                    fieldCode: "SAT_GST_AMOUNT",
                    fieldValue: gstAmount.toFixed(2)
                },
                {
                    fieldCode: "SAT_PREMIUM_WITH_GST",
                    fieldValue: premiumWithGst.toFixed(2)
                }
            ],

            overallRemark:
                document.getElementById("overallRemark")?.value?.trim() || null
        };

        const button =
            document.getElementById("iarSubmitResponseBtn");

        try {
            if (button) {
                button.disabled = true;
                button.textContent = "Submitting...";
            }

            const result = await PortalApi.post(
                `/api/insurance-company-rfq/rfqs/${record.assignmentId}/response`,
                payload
            );

            if (result?.success === false || result?.Success === false) {
                throw new Error(
                    result.message ||
                    result.Message ||
                    "The server rejected the response."
                );
            }

            // Read the response back from the database using the existing GET API.
            const verifyResult = await PortalApi.get(
                `/api/insurance-company-rfq/rfqs/${record.assignmentId}/response`
            );

            const saved =
                verifyResult?.data ??
                verifyResult?.Data ??
                verifyResult;

            const savedFields =
                saved?.fields ??
                saved?.Fields ??
                [];

            const findSavedField = code => savedFields.find(field =>
                String(
                    field.fieldCode ??
                    field.FieldCode ??
                    ""
                ).toUpperCase() === code
            );

            const gstPercentField =
                findSavedField("SAT_GST_PERCENT");

            const gstAmountField =
                findSavedField("SAT_GST_AMOUNT");

            const premiumField =
                findSavedField("SAT_PREMIUM_WITH_GST");

            const savedGstPercent = Number(
                gstPercentField?.fieldValue ??
                gstPercentField?.FieldValue
            );

            const savedGstAmount = Number(
                gstAmountField?.fieldValue ??
                gstAmountField?.FieldValue
            );

            const savedPremium = Number(
                premiumField?.fieldValue ??
                premiumField?.FieldValue
            );

            // Verify that the database values match the submitted values.
            const valuesSaved =
                Number.isFinite(savedGstPercent) &&
                Math.abs(savedGstPercent - gstPercent) < 0.005 &&

                Number.isFinite(savedGstAmount) &&
                Math.abs(savedGstAmount - gstAmount) < 0.005 &&

                Number.isFinite(savedPremium) &&
                Math.abs(savedPremium - premiumWithGst) < 0.005;

            if (!valuesSaved) {
                throw new Error(
                    "Response submitted, but saved GST values could not be verified. Please check the response fields table and API response."
                );
            }

            // Restore the values from the database.
            await this.loadSavedResponse(record.assignmentId);

            PortalUtils.showMessage(
                result?.message ||
                result?.Message ||
                "SAT response and GST values saved successfully."
            );

        } catch (error) {
            console.error("SAT response / GST save error:", error);

            PortalUtils.showMessage(
                error.message ||
                "Unable to save SAT GST values. Please try again."
            );

        } finally {
            if (button) {
                button.disabled = false;
                button.textContent = "Submit Response";
            }
        }
    },

    // ---------- Load previously saved response ----------

    async loadSavedResponse(assignmentId) {
        if (!assignmentId) return;

        try {
            const apiResult = await PortalApi.get(
                `/api/insurance-company-rfq/rfqs/${assignmentId}/response`
            );

            const saved =
                apiResult?.data ??
                apiResult?.Data ??
                apiResult;

            if (!saved) return;

            const savedDetails =
                saved.details ??
                saved.Details ??
                [];

            (this.responseItems || []).forEach(item => {
                const savedItem = savedDetails.find(x =>
                    String(
                        x.sectionCode ??
                        x.SectionCode ??
                        ""
                    ).toUpperCase() === item.sectionCode.toUpperCase() &&

                    String(
                        x.itemKey ??
                        x.ItemKey ??
                        ""
                    ).toUpperCase() === item.itemKey.toUpperCase()
                );

                if (!savedItem) return;

                const savedAgreed =
                    savedItem.agreed ??
                    savedItem.Agreed;

                if (savedAgreed !== null && savedAgreed !== undefined) {
                    const radioValue = savedAgreed ? "Yes" : "No";

                    const radio = document.querySelector(
                        `input[name="${item.inputName}_agreed_${item.index}"][value="${radioValue}"]`
                    );

                    if (radio) radio.checked = true;
                }

                const remarkInput = document.querySelector(
                    `input[name="${item.inputName}_remark_${item.index}"]`
                );

                if (remarkInput) {
                    remarkInput.value =
                        savedItem.remark ??
                        savedItem.Remark ??
                        "";
                }
            });

            const overallRemark =
                document.getElementById("overallRemark");

            if (overallRemark) {
                overallRemark.value =
                    saved.overallRemark ??
                    saved.OverallRemark ??
                    "";
            }

            const savedFields =
                saved.fields ??
                saved.Fields ??
                [];

            const findField = code => savedFields.find(x =>
                String(
                    x.fieldCode ??
                    x.FieldCode ??
                    ""
                ).toUpperCase() === code
            );

            const fieldValue = code => {
                const field = findField(code);

                return field?.fieldValue ??
                    field?.FieldValue ??
                    "";
            };

            const premiumInclGst =
                document.getElementById("premiumInclGst");

            const bagicCapacity =
                document.getElementById("bagicCapacity");

            if (premiumInclGst) {
                premiumInclGst.value =
                    fieldValue("PREMIUM_INCL_GST");
            }

            if (bagicCapacity) {
                bagicCapacity.value =
                    fieldValue("BAGIC_CAPACITY");
            }

            // Restore saved SAT GST values.
            const savedGstPercent =
                fieldValue("SAT_GST_PERCENT");

            const savedGstAmount =
                fieldValue("SAT_GST_AMOUNT");

            const gstPercentInput =
                document.getElementById("satGstPercent");

            const gstAmountInput =
                document.getElementById("satGstAmount");

            const premiumOutput =
                document.getElementById("satPremiumWithGst");

            const parseAmount = value => {
                if (
                    value === null ||
                    value === undefined ||
                    value === ""
                ) {
                    return NaN;
                }

                const parsed = Number(
                    String(value).replace(/,/g, "")
                );

                return Number.isFinite(parsed) ? parsed : NaN;
            };

            const formatMoney = value =>
                (Number.isFinite(value) ? value : 0)
                    .toLocaleString("en-IN", {
                        minimumFractionDigits: 2,
                        maximumFractionDigits: 2
                    });

            if (
                gstPercentInput &&
                savedGstPercent !== undefined &&
                savedGstPercent !== null &&
                savedGstPercent !== ""
            ) {
                gstPercentInput.value = savedGstPercent;
                this.satGstPercent = parseAmount(savedGstPercent);
            }

            if (
                gstAmountInput &&
                savedGstAmount !== undefined &&
                savedGstAmount !== null &&
                savedGstAmount !== ""
            ) {
                gstAmountInput.value = savedGstAmount;
                this.satGstAmount = parseAmount(savedGstAmount);
            }

            if (gstAmountInput && premiumOutput) {
                const amount = parseAmount(gstAmountInput.value);
                const percent = parseAmount(gstPercentInput?.value);

                this.satGstAmount =
                    Number.isFinite(amount) ? amount : 0;

                this.satGstPercent =
                    Number.isFinite(percent) ? percent : 0;

                this.satPremiumWithGst =
                    (Number(this.satSumInsured) || 0) +
                    this.satGstAmount;

                premiumOutput.textContent =
                    formatMoney(this.satPremiumWithGst);
            }

        } catch (error) {
            console.error(
                "Unable to load saved SAT response:",
                error
            );

            PortalUtils.showMessage(
                "Unable to load previously saved SAT response."
            );
        }
    }
};
