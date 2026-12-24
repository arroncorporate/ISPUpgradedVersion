window.PortalRouter = {
    views: {
        dashboard: "dashboardView", submitted: "submittedView", rfq: "rfqListView",
        rfqDetail: "rfqView", product: "productView", peeiDetail: "peeiView"
    },
    current: "dashboard",
    navigate(view, updateHash = true) {
        const targetId = this.views[view];
        if (!targetId) return;
        Object.entries(this.views).forEach(([key, id]) => {
            document.getElementById(id)?.classList.toggle("active", key === view);
        });
        const navigationView = ["rfqDetail", "peeiDetail", "product"].includes(view) ? "rfq" : view;
        document.querySelectorAll(".sidebar a[data-view]").forEach(a => {
            a.classList.toggle("active", a.dataset.view === navigationView);
        });
        this.current = view;
        if (updateHash) {
            const route = view === "dashboard" ? "dashboard" : view;
            const assignmentId = view === "rfqDetail"
                ? window.PortalRfq?.currentRecord?.assignmentId
                : null;
            const hash = assignmentId
                ? `${route}?assignmentId=${encodeURIComponent(assignmentId)}`
                : route;
            history.replaceState(null, "", `#${hash}`);
        }
        if (view === "rfq") window.PortalRfq?.load();
        if (view === "submitted") window.PortalSubmitted?.load();
    },
    fromHash() {
        const [route, query = ""] = location.hash.slice(1).split("?", 2);
        const map = {
            communication: "communication", business: "business",
            appointment: "appointment", rfq: "rfq", rfqDetail: "rfqDetail",
            peeiDetail: "peeiDetail", submitted: "submitted", dashboard: "dashboard"
        };
        if (["communication", "business", "appointment"].includes(route)) {
            this.navigate("dashboard", false);
            document.getElementById(route)?.scrollIntoView({ behavior: "smooth", block: "start" });
            return;
        }
        this.navigate(map[route] || "dashboard", false);

        const assignmentId = new URLSearchParams(query).get("assignmentId") ||
            (route === "rfqDetail" ? sessionStorage.getItem("portalRfqAssignmentId") : null);
        if (route === "rfqDetail" && assignmentId) {
            window.PortalRfq?.restoreDetail(assignmentId).catch(error => {
                console.error("RFQ detail restore failed:", error);
                PortalUtils.showMessage(`Unable to restore RFQ details: ${error.message}`);
            });
        }
    }



};

document.addEventListener("click", function (e) {
    const btn = e.target.closest("#backToRfqListBtn");

    if (!btn) return;

    window.PortalRouter.navigate("rfq");
});
document.addEventListener("click", function (e) {
    const btn = e.target.closest("#backToRfqListFromIarBtn");

    if (!btn) return;

    window.PortalRouter.navigate("rfq");
});

document.addEventListener("click", function (e) {
    const btn = e.target.closest("#backToRfqListFromPeeiBtn");

    if (!btn) return;

    window.PortalRouter.navigate("rfq");
});