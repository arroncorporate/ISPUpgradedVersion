window.PortalNavigation = {
  init() {
    document.querySelectorAll(".sidebar a[data-view]").forEach(a=>a.addEventListener("click",e=>{
      e.preventDefault();
      const key=a.dataset.view;
      if(key==="rfq"||key==="submitted") PortalRouter.navigate(key);
      else {
        PortalRouter.navigate("dashboard");
        document.getElementById(key)?.scrollIntoView({behavior:"smooth",block:"start"});
        history.replaceState(null,"",`#${key}`);
      }
    }));
    document.querySelectorAll("[data-open-view]").forEach(b=>b.addEventListener("click",()=>PortalRouter.navigate(b.dataset.openView)));
    document.getElementById("menuToggle")?.addEventListener("click",()=>document.querySelector(".sidebar")?.classList.toggle("sidebar-collapsed"));
    document.getElementById("logoutBtn")?.addEventListener("click",()=>PortalAuth.logout());
    document.getElementById("rfqSearch")?.addEventListener("input",()=>PortalRfq.render());
    ["productFilter","rfqStatusFilter"].forEach(id=>document.getElementById(id)?.addEventListener("change",()=>PortalRfq.render()));
    document.getElementById("clearRfqFilters")?.addEventListener("click",()=>{
      ["rfqSearch","productFilter","rfqStatusFilter"].forEach(id=>{const el=document.getElementById(id);if(el)el.value="";});
      PortalRfq.render();
    });
    document.getElementById("backToRfqListBtn")?.addEventListener("click",()=>PortalRouter.navigate("rfq"));
    document.getElementById("backToRfqBtn")?.addEventListener("click",()=>PortalRouter.navigate("dashboard"));
    document.getElementById("notificationBtn")?.addEventListener("click",()=>PortalUtils.showMessage("No new notifications."));
    document.getElementById("appointmentBtn")?.addEventListener("click",()=>PortalAppointment.open());
    document.getElementById("communicationBtn")?.addEventListener("click",()=>PortalCommunication.open());
    window.addEventListener("hashchange",()=>PortalRouter.fromHash());
  }
};
