window.PortalAuth = {
  // getLoginName() {
  //       const stored = sessionStorage.getItem("companyName")
  //           || sessionStorage.getItem("insuranceCompanyName")
  //       sessionStorage.getItem("loginName")
  //       || sessionStorage.getItem("userName")
  //       || sessionStorage.getItem("loginName")
  //           || sessionStorage.getItem("loginId");
  //       if (stored) return stored;

  //   const token = sessionStorage.getItem("authToken") || sessionStorage.getItem("token");
  //   if (token) {
  //     try {
  //         const payload = JSON.parse(atob(token.split(".")[1].replace(/-/g, "+").replace(/_/g,"/")));
  //         return payload.companyName || payload.company_name || payload.loginName
  //             || payload.unique_name || payload.login_Firstname || payload.email || payload.sub   || "Insurance Company";
  //     } catch (_) {}
  //   }
  //   return "Insurance Company";
    // },

    getLoginName() {

        const stored =
            sessionStorage.getItem("loginName") ||
            sessionStorage.getItem("name") ||
            sessionStorage.getItem("companyName") ||
            sessionStorage.getItem("insuranceCompanyName");

        if (stored) return stored;

        const token = sessionStorage.getItem("authToken")
            || sessionStorage.getItem("token");

        if (token) {
            try {
                const payload = JSON.parse(
                    atob(token.split(".")[1]
                        .replace(/-/g, "+")
                        .replace(/_/g, "/"))
                );

                return payload.companyName ||
                    payload.company_name ||
                    payload.loginName ||
                    payload.login_Firstname ||
                    "Insurance Company";

            } catch (e) {
                console.warn("JWT parsing failed:", e);
            }
        }

        return "Insurance Company";
    },
  renderIdentity() {
    const name = this.getLoginName();
    const welcome = document.querySelector(".welcome-text");
    if (welcome) welcome.textContent = `Welcome, ${name}`;
  },
  async logout() {
    const url = PortalConfig.logoutUrl;
    try {
      if (url) {
        await fetch(url, {method:"POST", headers:PortalApi.headers()});
      }
    } catch (e) {
      console.warn("Server logout request failed:", e);
    } finally {
      ["authToken","token","loginId","companyName","insuranceCompanyName","userName"]
        .forEach(k => sessionStorage.removeItem(k));
      ["authToken","token","loginId","companyName","insuranceCompanyName","userName"]
        .forEach(k => localStorage.removeItem(k));
      window.location.replace(PortalConfig.loginUrl);
    }
  },


    startSessionMonitor() {

        const token =
            sessionStorage.getItem("authToken") ||
            sessionStorage.getItem("token") ||
            localStorage.getItem("authToken") ||
            localStorage.getItem("token");

        if (!token) {
            this.handleSessionExpired();
            return;
        }

        try {

            const payload = JSON.parse(
                atob(
                    token.split(".")[1]
                        .replace(/-/g, "+")
                        .replace(/_/g, "/")
                )
            );

            if (!payload.exp) {
                console.error("JWT expiry (exp) not found.");
                this.handleSessionExpired();
                return;
            }

            const expiryTime = payload.exp * 1000;
            const remainingTime = expiryTime - Date.now();

            console.log(
                "JWT remaining time:",
                Math.floor(remainingTime / 1000),
                "seconds"
            );

            if (remainingTime <= 0) {
                this.handleSessionExpired();
                return;
            }

            setTimeout(() => {
                this.handleSessionExpired();
            }, remainingTime);

        }
        catch (error) {

            console.error("JWT parsing failed:", error);
            this.handleSessionExpired();

        }
    },


    handleSessionExpired() {

        console.warn("JWT expired. Redirecting to login page.");

        const keys = [
            "authToken",
            "token",
            "loginId",
            "loginName",
            "name",
            "companyName",
            "insuranceCompanyName",
            "userName"
        ];

        keys.forEach(key => {
            sessionStorage.removeItem(key);
            localStorage.removeItem(key);
        });

        window.location.href = PortalConfig.loginUrl;
    },

};


document.addEventListener("DOMContentLoaded", function () {

    console.log("PortalAuth initialized.");

    if (window.PortalAuth) {
        PortalAuth.startSessionMonitor();
    }

});
