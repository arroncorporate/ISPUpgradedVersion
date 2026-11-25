// Application bootstrap only. Product logic is never placed in this file.
document.addEventListener("DOMContentLoaded", () => {
  PortalAuth.renderIdentity();
  PortalNavigation.init();
  PortalDashboard.init();
  PortalRouter.fromHash();
});
