window.PortalApi = {
    headers(extra = {}) {
        const token = sessionStorage.getItem("authToken") || sessionStorage.getItem("token");
        const loginId = sessionStorage.getItem("loginId");
        return {
            "Accept": "application/json",
            ...(token ? { "Authorization": `Bearer ${token}` } : {}),
            ...(loginId ? { "X-Login-Id": loginId } : {}),
            ...extra
        };
    },
    // Builds the error for a failed request and keeps the server's own message (e.g. the reason for a 500).
    async failure(response, url) {
        let detail = "";
        try {
            const text = await response.text();
            try {
                const body = JSON.parse(text);
                detail = body?.message || body?.title || body?.detail || body?.error || "";
            } catch (_) {
                detail = String(text || "").slice(0, 300);
            }
        } catch (_) { /* body unreadable */ }
        const error = new Error(`HTTP ${response.status} for ${url}${detail ? " - " + detail : ""}`);
        error.status = response.status;
        error.serverMessage = detail;
        return error;
    },
    async get(url) {
        const response = await fetch(`${PortalConfig.apiBaseUrl}${url}`, {
            method: "GET", headers: this.headers()
        });
        if (!response.ok) throw await this.failure(response, url);
        return response.json();
    },
    async post(url, body) {
        const response = await fetch(`${PortalConfig.apiBaseUrl}${url}`, {
            method: "POST", headers: this.headers({ "Content-Type": "application/json" }),
            body: JSON.stringify(body)
        });
        if (!response.ok) throw await this.failure(response, url);
        return response.status === 204 ? null : response.json();
    }
};