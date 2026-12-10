window.PortalDashboard = {
  init() {
    document.querySelectorAll("[data-open-view]").forEach(el =>
      el.addEventListener("click", () => PortalRouter.navigate(el.dataset.openView))
    );
  }
};
