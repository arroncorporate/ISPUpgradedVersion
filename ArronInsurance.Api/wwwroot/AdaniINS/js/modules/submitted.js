/* Common Insurance Company Query & Reply - added to Submitted RFQ module.
   Existing Submitted RFQ listing, filters and View behaviour are retained. */

window.PortalSubmitted = {
    records: [],
    queryModalId: "insuranceQueryModal",

    async load() {
        const body = document.getElementById("submittedRows");
        if (!body) return;

        body.innerHTML = '<tr><td colspan="10">Loading submitted RFQs...</td></tr>';

        try {
            const result = await PortalApi.get(PortalConfig.endpoints.submittedIarRfqs);

            if (!result || result.success !== true) {
                throw new Error(result?.message || "Unable to load submitted RFQs.");
            }

            this.records = result.data || [];
            this.render();
        } catch (error) {
            console.error("Submitted RFQ loading failed:", error);
            body.innerHTML = `
                <tr><td colspan="10">Unable to load submitted RFQs: ${this.escape(error.message)}</td></tr>
            `;
        }
    },

    render() {
        const body = document.getElementById("submittedRows");
        if (!body) return;

        const search = (document.getElementById("submittedSearch")?.value || "").toLowerCase();
        const statusFilter = document.getElementById("submittedStatusFilter")?.value || "";

        const rows = this.records.filter(item => {
            const matchesSearch = !search || [
                item.quoteNumber, item.insuredName, item.productCode
            ].some(value => String(value || "").toLowerCase().includes(search));

            const matchesStatus = !statusFilter || item.responseStatus === statusFilter;
            return matchesSearch && matchesStatus;
        });

        if (!rows.length) {
            body.innerHTML = '<tr><td colspan="10">No submitted RFQs found.</td></tr>';
            return;
        }

        body.innerHTML = rows.map((item, index) => {
            const responseId = this.getResponseId(item);
            return `
                <tr>
                    <td>${this.escape(item.quoteNumber)}</td>
                    <td>${this.formatDate(item.sentDate)}</td>
                    <td>${this.escape(item.insuredName)}</td>
                    <td>${this.escape(item.productCode || "IAR")}</td>
                    <td>${this.escape(item.period)}</td>
                    <td>${this.formatDate(item.submittedDate)}</td>
                    <td>${this.getAgreedSummary(item.details)}</td>
                    <td>${this.escape(item.overallRemark || "-")}</td>
                    <td>${this.escape(item.responseStatus || "Submitted")}</td>

<td class="submitted-actions">
    <div class="submitted-action-buttons">
        <button type="button"
                class="rfq-view-btn"
                data-submitted-view="${index}">
            View
        </button>

        ${responseId ? `
            <button type="button"
                    class="rfq-view-btn query-action-btn"
                    data-query-response-id="${this.escape(responseId)}">
                Communication
            </button>

            <button type="button"
                    class="rfq-view-btn query-history-btn"
                    data-query-history-response-id="${this.escape(responseId)}">
                View Communication
            </button>
        ` : `
            <span title="ResponseId is not available for this submitted response">
                Query unavailable
            </span>
        `}
    </div>
</td>

                </tr>
            `;
        }).join("");

        body.querySelectorAll("[data-submitted-view]").forEach(button => {
            button.addEventListener("click", async () => {
                const index = Number(button.dataset.submittedView);
                const item = rows[index];
                if (!item) return;

                try {
                    button.disabled = true;
                    await window.PortalRfq.openSubmitted(item);
                } catch (error) {
                    console.error("Submitted RFQ detail error:", error);
                    PortalUtils.showMessage(`Unable to open RFQ: ${error.message}`);
                } finally {
                    button.disabled = false;
                }
            });
        });

        body.querySelectorAll("[data-query-response-id]").forEach(button => {
            button.addEventListener("click", () => {
                this.openQueryModal(button.dataset.queryResponseId, "new");
            });
        });

        body.querySelectorAll("[data-query-history-response-id]").forEach(button => {
            button.addEventListener("click", () => {
                this.openQueryModal(button.dataset.queryHistoryResponseId, "history");
            });
        });
    },

    getResponseId(item) {
        return item?.responseId ?? item?.ResponseId ?? null;
    },

    getQueryEndpoints() {
        const endpoints = PortalConfig?.endpoints?.insuranceQueries;
        if (!endpoints?.create || !endpoints?.history || !endpoints?.reply) {
            throw new Error("Query API endpoints are missing in PortalConfig.endpoints.insuranceQueries.");
        }
        return endpoints;
    },

    ensureQueryModal() {
        let modal = document.getElementById(this.queryModalId);
        if (modal) return modal;

        modal = document.createElement("div");
        modal.id = this.queryModalId;
        modal.className = "insurance-query-modal";
        modal.innerHTML = `
            <div class="insurance-query-dialog" role="dialog" aria-modal="true"
                 aria-labelledby="insuranceQueryTitle">
                <div class="insurance-query-header">
                    <h3 id="insuranceQueryTitle">Insurance Company Query</h3>
                    <button type="button" class="insurance-query-close" data-query-close
                        aria-label="Close">&times;</button>
                </div>
                <div class="insurance-query-content">
                    <div id="insuranceQueryForm">
                        <label for="insuranceQuerySubject">Subject</label>
                        <input id="insuranceQuerySubject" type="text" maxlength="250"
                            placeholder="Enter query subject">
                        <label for="insuranceQueryMessage">Query</label>
                        <textarea id="insuranceQueryMessage" rows="4"
                            placeholder="Write your query here"></textarea>
                        <button type="button" id="insuranceQuerySend" class="rfq-view-btn">
                            Send Query
                        </button>
                    </div>
                    <div id="insuranceQueryConversation" class="insurance-query-conversation"></div>
                    <div id="insuranceQueryReplyBox" class="insurance-query-reply-box" hidden>
                        <label for="insuranceQueryReply">Reply</label>
                        <textarea id="insuranceQueryReply" rows="3"
                            placeholder="Write your reply"></textarea>
                        <button type="button" id="insuranceQueryReplySend" class="rfq-view-btn">
                            Send Reply
                        </button>
                    </div>
                    <div id="insuranceQueryError" class="insurance-query-error" role="alert"></div>
                </div>
            </div>
        `;

        const style = document.createElement("style");
        style.textContent = `
            .insurance-query-modal{position:fixed;inset:0;z-index:99999;background:rgba(15,23,42,.58);
                display:none;align-items:center;justify-content:center;padding:18px}
            .insurance-query-modal.is-open{display:flex}
            .insurance-query-dialog{background:#fff;width:min(680px,100%);max-height:90vh;overflow:auto;
                border-radius:12px;box-shadow:0 18px 55px rgba(0,0,0,.25)}
            .insurance-query-header{display:flex;align-items:center;justify-content:space-between;
                padding:16px 20px;border-bottom:1px solid #e5e7eb}
            .insurance-query-header h3{margin:0;font-size:18px;color:#172554}
            .insurance-query-close{border:0;background:transparent;font-size:28px;cursor:pointer;color:#475569}
            .insurance-query-content{padding:20px}
            .insurance-query-content label{display:block;font-weight:600;margin:0 0 6px;color:#334155}
            .insurance-query-content input,.insurance-query-content textarea{box-sizing:border-box;width:100%;
                border:1px solid #cbd5e1;border-radius:7px;padding:10px;margin:0 0 14px;font:inherit}
            .insurance-query-content button{cursor:pointer}
            .insurance-query-conversation{margin-top:16px}
            .insurance-query-card{border:1px solid #e2e8f0;border-radius:8px;padding:12px;margin:10px 0}
            .insurance-query-card h4{margin:0 0 6px;color:#1e3a8a}
            .insurance-query-message{background:#f8fafc;border-radius:7px;padding:10px;margin-top:8px}
            .insurance-query-message small{display:block;color:#64748b;margin-bottom:5px}
            .insurance-query-error{color:#b91c1c;margin-top:10px}
            .insurance-query-reply-box{margin-top:18px;padding-top:14px;border-top:1px solid #e5e7eb}
            .submitted-actions{white-space:nowrap}
            .submitted-actions button{margin:2px}
            .query-closed-label{display:inline-block;margin-top:8px;padding:7px 10px;
                border-radius:6px;background:#fee2e2;color:#991b1b;font-size:13px;font-weight:600}
        `;
        document.head.appendChild(style);
        document.body.appendChild(modal);

        modal.addEventListener("click", event => {
            if (event.target === modal || event.target.closest("[data-query-close]")) {
                this.closeQueryModal();
            }
        });

        document.getElementById("insuranceQuerySend").addEventListener("click", () => this.createQuery());
        document.getElementById("insuranceQueryReplySend").addEventListener("click", () => this.sendReply());
        return modal;
    },

    async openQueryModal(responseId, mode) {
        this.activeResponseId = responseId;
        this.activeQueryId = null;

        const modal = this.ensureQueryModal();
        const form = document.getElementById("insuranceQueryForm");
        const replyBox = document.getElementById("insuranceQueryReplyBox");
        const conversation = document.getElementById("insuranceQueryConversation");

        document.getElementById("insuranceQueryTitle").textContent =
            mode === "new" ? "Raise Query" : "Query History";
        document.getElementById("insuranceQueryError").textContent = "";
        document.getElementById("insuranceQuerySubject").value = "";
        document.getElementById("insuranceQueryMessage").value = "";
        document.getElementById("insuranceQueryReply").value = "";

        form.hidden = mode !== "new";
        replyBox.hidden = true;
        conversation.innerHTML = mode === "history" ? "Loading query history..." : "";

        modal.classList.add("is-open");

        if (mode === "history") {
            await this.loadQueryHistory(responseId);
        }
    },

    closeQueryModal() {
        document.getElementById(this.queryModalId)?.classList.remove("is-open");
        this.activeResponseId = null;
        this.activeQueryId = null;
    },

    async createQuery() {
        const subject = document.getElementById("insuranceQuerySubject").value.trim();
        const message = document.getElementById("insuranceQueryMessage").value.trim();
        const errorBox = document.getElementById("insuranceQueryError");
        const button = document.getElementById("insuranceQuerySend");

        errorBox.textContent = "";
        if (!subject || !message) {
            errorBox.textContent = "Please enter both subject and query message.";
            return;
        }

        try {
            button.disabled = true;
            const url = this.getQueryEndpoints().create(this.activeResponseId);
            const result = await PortalApi.post(url, { subject, message });
            if (result?.success === false) throw new Error(result.message || "Unable to send query.");

            PortalUtils.showMessage("Query submitted successfully.");
            document.getElementById("insuranceQueryForm").hidden = true;
            document.getElementById("insuranceQueryTitle").textContent = "Query History";
            await this.loadQueryHistory(this.activeResponseId);
        } catch (error) {
            console.error("Create insurance query failed:", error);
            errorBox.textContent = error.message || "Unable to send query.";
        } finally {
            button.disabled = false;
        }
    },


    async loadQueryHistory(responseId) {
        const conversation = document.getElementById("insuranceQueryConversation");
        const errorBox = document.getElementById("insuranceQueryError");
        const replyBox = document.getElementById("insuranceQueryReplyBox");

        try {
            errorBox.textContent = "";

            const result = await PortalApi.get(
                this.getQueryEndpoints().history(responseId)
            );

            if (result?.success === false) {
                throw new Error(result.message || "Unable to load query history.");
            }

            const data = result?.data ?? result;
            const queries = Array.isArray(data)
                ? data
                : (data?.queries || data?.items || []);

            if (!queries.length) {
                conversation.innerHTML =
                    '<p>No queries found for this submitted response.</p>';
                replyBox.hidden = true;
                return;
            }

            conversation.innerHTML = queries.map(query => {
                const queryId =
                    query.queryId ?? query.QueryId ?? query.id ?? query.Id;

                const status = String(query.status ?? query.Status ?? "Open");
                const isClosed = status.toLowerCase() === "closed";
                const messages = query.messages ?? query.Messages ?? [];

                return `
                <div class="insurance-query-card">
                    <h4>${this.escape(query.subject ?? query.Subject ?? "Query")}</h4>

                    <div>
                        <strong>Status:</strong> ${this.escape(status)}
                    </div>

                    ${messages.map(message => {
                    const sender =
                        message.senderName ??
                        message.SenderName ??
                        message.senderType ??
                        message.SenderType ??
                        "User";

                    return `
                            <div class="insurance-query-message">
                                <small>
                                    ${this.escape(sender)}
                                    ·
                                    ${this.formatDateTime(
                        message.createdOn ??
                        message.CreatedOn ??
                        message.createdDate ??
                        message.CreatedDate
                    )}
                                </small>

                                ${this.escape(
                        message.message ?? message.Message
                    )}
                            </div>
                        `;
                }).join("")}

                    ${isClosed ? `
                        <span class="query-closed-label" aria-label="Query closed">
                            This query is closed. Replies are disabled.
                        </span>
                    ` : `
                        <button
                            type="button"
                            class="rfq-view-btn"
                            data-query-reply-id="${this.escape(queryId)}">
                            Reply
                        </button>
                    `}
                </div>
            `;
            }).join("");

            conversation.querySelectorAll("[data-query-reply-id]")
                .forEach(button => {
                    button.addEventListener("click", () => {
                        this.activeQueryId = button.dataset.queryReplyId;
                        replyBox.hidden = false;

                        document.getElementById("insuranceQueryReply").focus();
                    });
                });

        } catch (error) {
            console.error("Load insurance query history failed:", error);
            conversation.innerHTML = "";
            errorBox.textContent =
                error.message || "Unable to load query history.";
        }
    },


    async loadQueryHistoryOld(responseId) {
        const conversation = document.getElementById("insuranceQueryConversation");
        const errorBox = document.getElementById("insuranceQueryError");
        const replyBox = document.getElementById("insuranceQueryReplyBox");

        try {
            errorBox.textContent = "";
            const result = await PortalApi.get(this.getQueryEndpoints().history(responseId));
            if (result?.success === false) throw new Error(result.message || "Unable to load query history.");

            const data = result?.data ?? result;
            const queries = Array.isArray(data) ? data : (data?.queries || data?.items || []);
            if (!queries.length) {
                conversation.innerHTML = '<p>No queries found for this submitted response.</p>';
                replyBox.hidden = true;
                return;
            }

            conversation.innerHTML = queries.map(query => {
                const queryId = query.queryId ?? query.QueryId ?? query.id ?? query.Id;
                const status = String(query.status ?? query.Status ?? "Open");
                const isClosed = status.toLowerCase() === "closed";
                const messages = query.messages ?? query.Messages ?? [];
                return `
                    <div class="insurance-query-card">
                        <h4>${this.escape(query.subject ?? query.Subject ?? "Query")}</h4>
                        <div><strong>Status:</strong> ${this.escape(status)}</div>
                        ${messages.map(message => `
                            <div class="insurance-query-message">
                                <small>${this.escape(message.senderName ?? message.senderLoginId ??
                                    message.SenderLoginId ?? "User")} ·
                                    ${this.formatDateTime(message.createdOn ?? message.CreatedOn)}</small>
                                ${this.escape(message.message ?? message.Message)}
                            </div>
                        `).join("")}
                        ${isClosed ? `
                            <span class="query-closed-label" aria-label="Query closed">This query is closed. Replies are disabled.</span>
                        ` : `
                            <button type="button" class="rfq-view-btn" data-query-reply-id="${this.escape(queryId)}">
                                Reply
                            </button>
                        `}
                    </div>
                `;
            }).join("");

            conversation.querySelectorAll("[data-query-reply-id]").forEach(button => {
                button.addEventListener("click", () => {
                    this.activeQueryId = button.dataset.queryReplyId;
                    replyBox.hidden = false;
                    document.getElementById("insuranceQueryReply").focus();
                });
            });
        } catch (error) {
            console.error("Load insurance query history failed:", error);
            conversation.innerHTML = "";
            errorBox.textContent = error.message || "Unable to load query history.";
        }
    },

    async sendReply() {
        const message = document.getElementById("insuranceQueryReply").value.trim();
        const errorBox = document.getElementById("insuranceQueryError");
        const button = document.getElementById("insuranceQueryReplySend");
        errorBox.textContent = "";

        if (!this.activeQueryId) {
            errorBox.textContent = "Select a query before replying.";
            return;
        }
        if (!message) {
            errorBox.textContent = "Please enter a reply.";
            return;
        }

        try {
            button.disabled = true;
            const url = this.getQueryEndpoints().reply(this.activeQueryId);
            const result = await PortalApi.post(url, { message });
            if (result?.success === false) throw new Error(result.message || "Unable to send reply.");

            document.getElementById("insuranceQueryReply").value = "";
            document.getElementById("insuranceQueryReplyBox").hidden = true;
            PortalUtils.showMessage("Reply sent successfully.");
            await this.loadQueryHistory(this.activeResponseId);
        } catch (error) {
            console.error("Send insurance query reply failed:", error);
            errorBox.textContent = error.message || "Unable to send reply.";
        } finally {
            button.disabled = false;
        }
    },

    getAgreedSummary(details) {
        if (!Array.isArray(details) || !details.length) return "-";
        const agreed = details.filter(x => x.agreed === true).length;
        const notAgreed = details.filter(x => x.agreed === false).length;
        return `${agreed} Agreed / ${notAgreed} Not Agreed`;
    },

    formatDate(value) {
        if (!value) return "-";
        const date = new Date(value);
        if (isNaN(date.getTime())) return "-";
        return date.toLocaleDateString("en-IN", { day: "2-digit", month: "short", year: "numeric" });
    },

    formatDateTime(value) {
        if (!value) return "";
        const date = new Date(value);
        if (isNaN(date.getTime())) return "";
        return date.toLocaleString("en-IN");
    },

    escape(value) {
        return String(value ?? "").replace(/[&<>"']/g, char => ({
            "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
        })[char]);
    }
};
