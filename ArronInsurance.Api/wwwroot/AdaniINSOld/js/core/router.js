window.PortalRouter = {
  views: {
    dashboard:"dashboardView", submitted:"submittedView", rfq:"rfqListView",
    rfqDetail:"rfqView", product:"productView"
  },
  current:"dashboard",
  navigate(view, updateHash=true) {
    const targetId = this.views[view];
    if (!targetId) return;
    Object.entries(this.views).forEach(([key,id]) => {
      document.getElementById(id)?.classList.toggle("active", key === view);
    });
    document.querySelectorAll(".sidebar a[data-view]").forEach(a => {
      a.classList.toggle("active", a.dataset.view === view);
    });
    this.current = view;
    if (updateHash) {
      const hash = view === "dashboard" ? "dashboard" : view;
      history.replaceState(null,"",`#${hash}`);
    }
    if (view === "rfq") window.PortalRfq?.load();
    if (view === "submitted") window.PortalSubmitted?.load();
  },
  fromHash() {
    const hash = location.hash.replace("#","");
    const map = {communication:"communication", business:"business",
      appointment:"appointment", rfq:"rfq", submitted:"submitted", dashboard:"dashboard"};
    if (["communication","business","appointment"].includes(hash)) {
      this.navigate("dashboard",false);
      document.getElementById(hash)?.scrollIntoView({behavior:"smooth",block:"start"});
      return;
    }
    this.navigate(map[hash] || "dashboard",false);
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