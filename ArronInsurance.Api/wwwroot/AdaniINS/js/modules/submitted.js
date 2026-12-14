/* Common Insurance Company Query & Reply - added to Submitted RFQ module.
   Existing Submitted RFQ listing, filters and View behaviour are retained. */

window.PortalSubmitted = {
    records: [],
    queryModalId: "insuranceQueryModal",
    selectedQueryFiles: [],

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
                        <label for="insuranceQueryFiles">Attach File</label>
                        <input id="insuranceQueryFiles" type="file" multiple
                            accept=".pdf,.xlsx,.xls,.doc,.docx,.jpg,.jpeg,.png">
                        <div id="insuranceQuerySelectedFiles" class="query-selected-files"></div>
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
            .query-message-attachments{display:flex;flex-wrap:wrap;gap:8px;margin-top:10px}
            .query-message-attachment{display:inline-flex;align-items:center;gap:8px;flex-wrap:wrap;
                padding:7px 10px;border:1px solid #cbd5e1;border-radius:7px;background:#fff;font-size:13px}
            .query-message-attachment button{border:0;border-radius:5px;padding:5px 9px;
                background:#1d4ed8;color:#fff;font-weight:600}
            .insurance-query-error{color:#b91c1c;margin-top:10px}
            .query-selected-files{display:flex;flex-direction:column;gap:7px;margin:-5px 0 14px}
            .query-selected-file{display:flex;align-items:center;justify-content:space-between;gap:10px;
                padding:8px 10px;background:#f8fafc;border:1px solid #e2e8f0;border-radius:7px;font-size:13px}
            .query-selected-file button{border:0;border-radius:5px;padding:4px 9px;background:#b91c1c;color:#fff}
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
        document.getElementById("insuranceQueryFiles").addEventListener("change", event => {
            const picked = Array.from(event.target.files || []);
            const allowed = /\.(pdf|xlsx?|docx?|jpe?g|png)$/i;
            const invalid = picked.find(file => !allowed.test(file.name));
            if (invalid) {
                document.getElementById("insuranceQueryError").textContent = `File type not allowed: ${invalid.name}`;
                event.target.value = "";
                return;
            }
            if (this.selectedQueryFiles.length + picked.length > 5) {
                document.getElementById("insuranceQueryError").textContent = "You can attach a maximum of 5 files.";
                event.target.value = "";
                return;
            }
            this.selectedQueryFiles.push(...picked);
            event.target.value = "";
            this.renderSelectedQueryFiles();
            document.getElementById("insuranceQueryError").textContent = "";
        });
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
        this.selectedQueryFiles = [];
        document.getElementById("insuranceQueryFiles").value = "";
        this.renderSelectedQueryFiles();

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

    renderSelectedQueryFiles() {
        const container = document.getElementById("insuranceQuerySelectedFiles");
        if (!container) return;
        container.innerHTML = this.selectedQueryFiles.map((file, index) => {
            const size = file.size >= 1024 * 1024
                ? `${(file.size / (1024 * 1024)).toFixed(2)} MB`
                : `${(file.size / 1024).toFixed(1)} KB`;
            return `<div class="query-selected-file">
                <span>📎 ${this.escape(file.name)} <small>(${size})</small></span>
                <button type="button" data-remove-query-file="${index}">X</button>
            </div>`;
        }).join("");
        container.querySelectorAll("[data-remove-query-file]").forEach(button => {
            button.addEventListener("click", () => {
                this.selectedQueryFiles.splice(Number(button.dataset.removeQueryFile), 1);
                this.renderSelectedQueryFiles();
            });
        });
    },

    async uploadQueryAttachments(messageId) {
        if (!this.selectedQueryFiles.length) return;
        const formData = new FormData();
        formData.append("MessageId", messageId);
        this.selectedQueryFiles.forEach(file => formData.append("Files", file));
        const response = await fetch(
            `${PortalConfig.apiBaseUrl}/api/insurance-company-queries/attachments/upload`,
            { method: "POST", headers: PortalApi.headers(), body: formData }
        );
        if (!response.ok) {
            const errorText = await response.text().catch(() => "");
            throw new Error(errorText || `Attachment upload failed (HTTP ${response.status}).`);
        }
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

            if (this.selectedQueryFiles.length) {
                const messageId = result?.messageId ?? result?.MessageId ??
                    result?.data?.messageId ?? result?.data?.MessageId;
                if (!messageId) {
                    throw new Error("Query was created, but API did not return MessageId. Update CreateQuery API to return messageId before uploading attachments.");
                }
                await this.uploadQueryAttachments(messageId);
            }

            this.selectedQueryFiles = [];
            document.getElementById("insuranceQueryFiles").value = "";
            this.renderSelectedQueryFiles();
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

    renderMessageAttachments(attachments) {
        if (!Array.isArray(attachments) || attachments.length === 0) return "";
        return `
            <div class="query-message-attachments">
                ${attachments.map(file => {
                    const attachmentId =
                        file.attachmentId ?? file.AttachmentId ?? file.id ?? file.Id;
                    const fileName = file.fileName ?? file.FileName ?? "Attachment";
                    const fileSize = Number(file.fileSize ?? file.FileSize ?? 0);
                    const sizeText = fileSize
                        ? (fileSize >= 1024 * 1024
                            ? `${(fileSize / (1024 * 1024)).toFixed(2)} MB`
                            : `${(fileSize / 1024).toFixed(1)} KB`)
                        : "";
                    if (!attachmentId) {
                        return `<span class="query-message-attachment">
                            📎 ${this.escape(fileName)} ${sizeText ? `(${sizeText})` : ""}
                        </span>`;
                    }
                    return `
                        <div class="query-message-attachment">
                            <span>📎 ${this.escape(fileName)} ${sizeText ? `(${sizeText})` : ""}</span>
                            <button type="button"
                                data-query-attachment-download="${this.escape(attachmentId)}"
                                data-file-name="${this.escape(fileName)}">Download</button>
                        </div>`;
                }).join("")}
            </div>`;
    },

    async downloadQueryAttachment(attachmentId, fileName) {
        try {
            const url = `${PortalConfig.apiBaseUrl}/api/insurance-company-queries/attachments/${encodeURIComponent(attachmentId)}/download`;
            const response = await fetch(url, {
                method: "GET",
                headers: PortalApi.headers()
            });
            if (!response.ok) throw new Error(`Attachment download failed (HTTP ${response.status}).`);
            const blob = await response.blob();
            const objectUrl = URL.createObjectURL(blob);
            const link = document.createElement("a");
            link.href = objectUrl;
            link.download = fileName || "Attachment";
            document.body.appendChild(link);
            link.click();
            link.remove();
            URL.revokeObjectURL(objectUrl);
        } catch (error) {
            console.error("Query attachment download failed:", error);
            PortalUtils.showMessage(error.message || "Unable to download attachment.");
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

                                ${this.renderMessageAttachments(
                        message.attachments ?? message.Attachments ?? []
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

            conversation.querySelectorAll("[data-query-attachment-download]")
                .forEach(button => {
                    button.addEventListener("click", () => {
                        this.downloadQueryAttachment(
                            button.dataset.queryAttachmentDownload,
                            button.dataset.fileName || "Attachment"
                        );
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
