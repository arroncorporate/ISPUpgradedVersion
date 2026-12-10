window.PortalApi = {
  headers(extra = {}) {
    const token = sessionStorage.getItem("authToken") || sessionStorage.getItem("token");
    const loginId = sessionStorage.getItem("loginId");
    return {
      "Accept":"application/json",
      ...(token ? {"Authorization":`Bearer ${token}`} : {}),
      ...(loginId ? {"X-Login-Id":loginId} : {}),
      ...extra
    };
  },
  async get(url) {
    const response = await fetch(`${PortalConfig.apiBaseUrl}${url}`, {
      method:"GET", headers:this.headers()
    });
    if (!response.ok) throw new Error(`HTTP ${response.status} for ${url}`);
    return response.json();
  },
  async post(url, body) {
    const response = await fetch(`${PortalConfig.apiBaseUrl}${url}`, {
      method:"POST", headers:this.headers({"Content-Type":"application/json"}),
      body:JSON.stringify(body)
    });
    if (!response.ok) throw new Error(`HTTP ${response.status} for ${url}`);
    return response.status === 204 ? null : response.json();
  }
};
