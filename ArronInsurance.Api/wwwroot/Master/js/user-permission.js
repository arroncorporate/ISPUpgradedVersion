// (() => {
//     "use strict";

//     const API = "/api/master/user-permission";
//     const PAGE_SIZE = 10;

//     let locationId = 1;
//     let currentUserId = 0;

//     // All records received from API
//     let allPermissions = [];

//     // Current page
//     let currentPage = 1;

//     const $ = id => document.getElementById(id);

//     document.addEventListener("DOMContentLoaded", async () => {

//         $("year").textContent = new Date().getFullYear();

//         locationId = getLocationId();

//         $("locationText").textContent = `Location ID: ${locationId}`;

//         $("moduleWrap").style.display =
//             locationId === 1 ? "block" : "none";

//         $("otherLocationWrap").style.display =
//             locationId === 1 ? "flex" : "none";

//         wireEvents();

//         await loadModules();

//         await loadUsers();
//     });


//     // ============================================================
//     // LOCATION
//     // ============================================================

//     function getLocationId() {

//         const keys = [
//             "LocationID",
//             "locationId",
//             "LocationId"
//         ];

//         for (const key of keys) {

//             const value =
//                 sessionStorage.getItem(key) ||
//                 localStorage.getItem(key);

//             const id = Number(value);

//             if (Number.isInteger(id) && id > 0) {
//                 return id;
//             }
//         }

//         return 1;
//     }


//     // ============================================================
//     // EVENTS
//     // ============================================================

//     function wireEvents() {

//         $("ddlUser").addEventListener(
//             "change",
//             loadPermissions
//         );


//         $("btnRefresh").addEventListener(
//             "click",
//             async () => {

//                 await loadUsers();

//                 if (currentUserId) {
//                     await loadPermissions();
//                 }
//             }
//         );


//         $("btnClear").addEventListener(
//             "click",
//             clearPermissions
//         );


//         $("btnSubmit").addEventListener(
//             "click",
//             savePermissions
//         );


//         // Header permission checkboxes
//         $("allAdd").addEventListener(
//             "change",
//             e => setAll("addStatus", e.target.checked)
//         );


//         $("allEdit").addEventListener(
//             "change",
//             e => setAll("editStatus", e.target.checked)
//         );


//         $("allUpdate").addEventListener(
//             "change",
//             e => setAll("updateStatus", e.target.checked)
//         );


//         $("allDelete").addEventListener(
//             "change",
//             e => setAll("deleteStatus", e.target.checked)
//         );


//         $("allPlacement").addEventListener(
//             "change",
//             e => setAll(
//                 "placementSlipStatus",
//                 e.target.checked
//             )
//         );
//     }


//     // ============================================================
//     // MODULES
//     // ============================================================

//     async function loadModules() {

//         try {

//             const response = await fetch(
//                 `${API}/modules`,
//                 {
//                     cache: "no-store"
//                 }
//             );

//             if (!response.ok) {
//                 throw new Error(await response.text());
//             }

//             const modules = await response.json();

//             $("moduleList").innerHTML =
//                 modules.map(m => `
//                     <label class="module-item">

//                         <input
//                             type="checkbox"
//                             class="module-check"
//                             value="${escapeAttr(m.value)}"
//                             data-module-name="${escapeAttr(m.name)}">

//                         <span>
//                             ${escapeHtml(m.name)}
//                         </span>

//                     </label>
//                 `).join("");


//             // IMPORTANT:
//             // Add filtering event to every module checkbox
//             document
//                 .querySelectorAll(".module-check")
//                 .forEach(checkbox => {

//                     checkbox.addEventListener(
//                         "change",
//                         () => {

//                             currentPage = 1;

//                             renderTable();
//                         }
//                     );

//                 });


//         } catch (error) {

//             showMessage(
//                 getError(error),
//                 "error"
//             );
//         }
//     }


//     // ============================================================
//     // GET SELECTED MODULES
//     // ============================================================

//     function getSelectedModules() {

//         return Array.from(
//             document.querySelectorAll(".module-check:checked")
//         ).map(checkbox => ({
//             value: String(checkbox.value || "").trim(),
//             name: String(
//                 checkbox.getAttribute("data-module-name") || ""
//             ).trim().toLowerCase()
//         }));
//     }


//     // ============================================================
//     // FILTER PERMISSIONS
//     // ============================================================

//     function getFilteredPermissions() {

//         const selectedModules = getSelectedModules();

//         // No module selected => show all records.
//         if (selectedModules.length === 0) {
//             return allPermissions;
//         }

//         return allPermissions.filter(permission => {

//             const pageUnderName = String(
//                 permission.pageUnderName || ""
//             ).trim().toLowerCase();

//             const parents = String(
//                 permission.parents || ""
//             ).trim();

//             const pageUnderId = String(
//                 permission.pageUnderId || ""
//             ).trim();

//             return selectedModules.some(module => {

//                 // Primary match: calculated Parents = module ID.
//                 if (
//                     module.value &&
//                     parents &&
//                     parents === module.value
//                 ) {
//                     return true;
//                 }

//                 // Fallback: direct PageUnderID = module ID.
//                 if (
//                     module.value &&
//                     pageUnderId &&
//                     pageUnderId === module.value
//                 ) {
//                     return true;
//                 }

//                 // Fallback: direct parent name.
//                 if (
//                     module.name &&
//                     pageUnderName === module.name
//                 ) {
//                     return true;
//                 }

//                 // Fallback for hierarchy text.
//                 if (
//                     module.name &&
//                     (
//                         pageUnderName.startsWith(`${module.name}-->`) ||
//                         pageUnderName.startsWith(`${module.name} ->`) ||
//                         pageUnderName.includes(`-->${module.name}`) ||
//                         pageUnderName.includes(`->${module.name}`)
//                     )
//                 ) {
//                     return true;
//                 }

//                 return false;
//             });
//         });
//     }


//     // ============================================================
//     // USERS
//     // ============================================================

//     async function loadUsers() {

//         try {

//             const response = await fetch(
//                 `${API}/users?locationId=${encodeURIComponent(locationId)}`,
//                 {
//                     cache: "no-store"
//                 }
//             );

//             if (!response.ok) {
//                 throw new Error(await response.text());
//             }

//             const users = await response.json();

//             const select = $("ddlUser");

//             select.innerHTML =
//                 `<option value="">Select User</option>`;


//             users.forEach(user => {

//                 const option =
//                     document.createElement("option");

//                 option.value = user.userId;

//                 option.textContent =
//                     user.displayName ||
//                     user.userName;

//                 select.appendChild(option);
//             });


//             currentUserId = 0;

//             allPermissions = [];

//             currentPage = 1;

//             renderTable();


//         } catch (error) {

//             showMessage(
//                 getError(error),
//                 "error"
//             );
//         }
//     }


//     // ============================================================
//     // LOAD PERMISSIONS
//     // ============================================================

//     async function loadPermissions() {

//         currentUserId =
//             Number(
//                 $("ddlUser").value || 0
//             );


//         if (!currentUserId) {

//             allPermissions = [];

//             currentPage = 1;

//             renderTable();

//             return;
//         }


//         try {

//             showMessage(
//                 "Loading permissions...",
//                 "success"
//             );


//             const response = await fetch(
//                 `${API}/list?userId=${currentUserId}&locationId=${locationId}&mode=old`,
//                 {
//                     cache: "no-store"
//                 }
//             );


//             if (!response.ok) {

//                 throw new Error(
//                     await response.text()
//                 );
//             }


//             allPermissions =
//                 await response.json();


//             currentPage = 1;

//             hideMessage();

//             renderTable();


//         } catch (error) {

//             showMessage(
//                 getError(error),
//                 "error"
//             );

//             allPermissions = [];

//             renderTable();
//         }
//     }


//     // ============================================================
//     // RENDER TABLE
//     // ============================================================

//     function renderTable() {

//         const body =
//             $("permissionTableBody");


//         // IMPORTANT:
//         // Use filtered records for display
//         const filteredPermissions =
//             getFilteredPermissions();


//         const total =
//             filteredPermissions.length;


//         $("permissionCount").textContent =
//             `${total} record${total === 1 ? "" : "s"}`;


//         const totalPages =
//             Math.max(
//                 1,
//                 Math.ceil(
//                     total / PAGE_SIZE
//                 )
//             );


//         if (currentPage > totalPages) {
//             currentPage = totalPages;
//         }


//         if (!total) {

//             body.innerHTML = `
//                 <tr>
//                     <td colspan="8" class="empty">
//                         ${currentUserId
//                     ? "No permission records found for the selected module."
//                     : "Select a user to load permissions."
//                 }
//                     </td>
//                 </tr>
//             `;

//             renderPagination();

//             resetHeaderChecks();

//             return;
//         }


//         const start =
//             (currentPage - 1) *
//             PAGE_SIZE;


//         const page =
//             filteredPermissions.slice(
//                 start,
//                 start + PAGE_SIZE
//             );


//         body.innerHTML =
//             page.map((p, i) => `

//                 <tr data-page-id="${p.pageId}">

//                     <td class="index-col">
//                         ${start + i + 1}
//                     </td>

//                     <td>
//                         ${escapeHtml(
//                 p.pageUnderName || "--"
//             )}
//                     </td>

//                     <td>
//                         ${escapeHtml(
//                 p.pageName || ""
//             )}
//                     </td>

//                     ${checkCell(
//                 p,
//                 "addStatus"
//             )}

//                     ${checkCell(
//                 p,
//                 "editStatus"
//             )}

//                     ${checkCell(
//                 p,
//                 "updateStatus"
//             )}

//                     ${checkCell(
//                 p,
//                 "deleteStatus"
//             )}

//                     ${checkCell(
//                 p,
//                 "placementSlipStatus"
//             )}

//                 </tr>

//             `).join("");


//         body
//             .querySelectorAll(
//                 "input[data-page-id]"
//             )
//             .forEach(input => {

//                 input.addEventListener(
//                     "change",
//                     e => {

//                         const item =
//                             allPermissions.find(
//                                 x =>
//                                     Number(
//                                         x.pageId
//                                     ) ===
//                                     Number(
//                                         e.target.dataset.pageId
//                                     )
//                             );


//                         if (item) {

//                             item[
//                                 e.target.dataset.field
//                             ] =
//                                 e.target.checked;
//                         }


//                         updateHeaderChecks();
//                     }
//                 );

//             });


//         renderPagination();

//         updateHeaderChecks();
//     }


//     // ============================================================
//     // CHECKBOX CELL
//     // ============================================================

//     function checkCell(item, field) {

//         return `
//             <td class="check-col">

//                 <div class="row-check">

//                     <input
//                         type="checkbox"
//                         data-page-id="${item.pageId}"
//                         data-field="${field}"
//                         ${item[field]
//                 ? "checked"
//                 : ""
//             }
//                     >

//                 </div>

//             </td>
//         `;
//     }


//     // ============================================================
//     // SELECT ALL
//     // ============================================================

//     function setAll(field, checked) {

//         // IMPORTANT:
//         // Only modify currently filtered module records
//         const filteredPermissions =
//             getFilteredPermissions();


//         filteredPermissions.forEach(
//             permission => {

//                 const item =
//                     allPermissions.find(
//                         x =>
//                             Number(x.pageId) ===
//                             Number(permission.pageId)
//                     );


//                 if (item) {
//                     item[field] = checked;
//                 }
//             }
//         );


//         renderTable();
//     }


//     // ============================================================
//     // HEADER CHECKBOX STATUS
//     // ============================================================

//     function updateHeaderChecks() {

//         const filteredPermissions =
//             getFilteredPermissions();


//         const fields = [

//             [
//                 "allAdd",
//                 "addStatus"
//             ],

//             [
//                 "allEdit",
//                 "editStatus"
//             ],

//             [
//                 "allUpdate",
//                 "updateStatus"
//             ],

//             [
//                 "allDelete",
//                 "deleteStatus"
//             ],

//             [
//                 "allPlacement",
//                 "placementSlipStatus"
//             ]

//         ];


//         fields.forEach(
//             ([id, field]) => {

//                 const box = $(id);


//                 box.checked =
//                     filteredPermissions.length > 0 &&
//                     filteredPermissions.every(
//                         p => !!p[field]
//                     );


//                 box.indeterminate =
//                     filteredPermissions.some(
//                         p => !!p[field]
//                     )
//                     &&
//                     !box.checked;
//             }
//         );
//     }


//     // ============================================================
//     // RESET HEADER
//     // ============================================================

//     function resetHeaderChecks() {

//         [
//             "allAdd",
//             "allEdit",
//             "allUpdate",
//             "allDelete",
//             "allPlacement"

//         ].forEach(id => {

//             $(id).checked = false;

//             $(id).indeterminate = false;

//         });
//     }


//     // ============================================================
//     // SAVE
//     // ============================================================

//     async function savePermissions() {

//         if (!currentUserId) {

//             showMessage(
//                 "Please select a user.",
//                 "error"
//             );

//             return;
//         }


//         const payload = {

//             userId: currentUserId,

//             locationId: locationId,

//             applyAllLocation:
//                 locationId === 1
//                     ? $("applyAllLocation").checked
//                     : false,

//             mode: "old",

//             // IMPORTANT:
//             // Save ALL permissions, not just filtered ones
//             permissions:
//                 allPermissions.map(p => ({

//                     pageId:
//                         Number(p.pageId),

//                     pageUnderId:
//                         Number(
//                             p.pageUnderId || 0
//                         ),

//                     addStatus:
//                         !!p.addStatus,

//                     editStatus:
//                         !!p.editStatus,

//                     updateStatus:
//                         !!p.updateStatus,

//                     deleteStatus:
//                         !!p.deleteStatus,

//                     placementSlipStatus:
//                         !!p.placementSlipStatus
//                 }))
//         };


//         const button =
//             $("btnSubmit");


//         button.disabled = true;

//         button.textContent =
//             "Saving...";


//         try {

//             const response =
//                 await fetch(
//                     `${API}/save`,
//                     {
//                         method: "POST",

//                         headers: {
//                             "Content-Type":
//                                 "application/json"
//                         },

//                         body:
//                             JSON.stringify(
//                                 payload
//                             )
//                     }
//                 );


//             const result =
//                 await response
//                     .json()
//                     .catch(() => ({}));


//             if (!response.ok) {

//                 throw new Error(
//                     result.message ||
//                     "Unable to save permissions."
//                 );
//             }


//             showMessage(
//                 result.message ||
//                 "Information successfully saved.",
//                 "success"
//             );


//             await loadPermissions();


//         } catch (error) {

//             showMessage(
//                 getError(error),
//                 "error"
//             );


//         } finally {

//             button.disabled = false;

//             button.textContent =
//                 "Save Permissions";
//         }
//     }


//     // ============================================================
//     // CLEAR
//     // ============================================================

//     function clearPermissions() {

//         if (!currentUserId) {
//             return;
//         }


//         // Clear only the currently visible/filtered module
//         const filteredPermissions =
//             getFilteredPermissions();


//         filteredPermissions.forEach(
//             permission => {

//                 const item =
//                     allPermissions.find(
//                         x =>
//                             Number(x.pageId) ===
//                             Number(permission.pageId)
//                     );


//                 if (item) {

//                     item.addStatus = false;

//                     item.editStatus = false;

//                     item.updateStatus = false;

//                     item.deleteStatus = false;

//                     item.placementSlipStatus =
//                         false;
//                 }
//             }
//         );


//         $("applyAllLocation").checked =
//             false;


//         renderTable();

//         hideMessage();
//     }


//     // ============================================================
//     // PAGINATION
//     // ============================================================

//     function renderPagination() {

//         const filteredPermissions =
//             getFilteredPermissions();


//         const total =
//             filteredPermissions.length;


//         const totalPages =
//             Math.ceil(
//                 total / PAGE_SIZE
//             );


//         const info =
//             $("paginationInfo");


//         const pagination =
//             $("pagination");


//         pagination.innerHTML = "";


//         if (!total) {

//             info.textContent =
//                 "Showing 0–0 of 0";

//             return;
//         }


//         const start =
//             (currentPage - 1) *
//             PAGE_SIZE +
//             1;


//         const end =
//             Math.min(
//                 currentPage * PAGE_SIZE,
//                 total
//             );


//         info.textContent =
//             `Showing ${start}–${end} of ${total}`;


//         addPageButton(
//             "First",
//             1,
//             currentPage === 1
//         );


//         addPageButton(
//             "Previous",
//             currentPage - 1,
//             currentPage === 1
//         );


//         getPageNumbers(
//             currentPage,
//             totalPages
//         ).forEach(page => {

//             if (page === "...") {

//                 const s =
//                     document.createElement(
//                         "span"
//                     );

//                 s.className =
//                     "page-dots";

//                 s.textContent =
//                     "...";

//                 pagination.appendChild(s);

//             } else {

//                 addPageButton(
//                     String(page),
//                     page,
//                     false,
//                     page === currentPage
//                 );
//             }

//         });


//         addPageButton(
//             "Next",
//             currentPage + 1,
//             currentPage === totalPages
//         );


//         addPageButton(
//             "Last",
//             totalPages,
//             currentPage === totalPages
//         );
//     }


//     function addPageButton(
//         text,
//         page,
//         disabled,
//         active = false
//     ) {

//         const b =
//             document.createElement(
//                 "button"
//             );


//         b.type = "button";

//         b.textContent = text;

//         b.disabled = disabled;


//         if (active) {
//             b.classList.add("active");
//         }


//         b.addEventListener(
//             "click",
//             () => {

//                 currentPage = page;

//                 renderTable();
//             }
//         );


//         $("pagination")
//             .appendChild(b);
//     }


//     function getPageNumbers(
//         current,
//         total
//     ) {

//         if (total <= 7) {

//             return Array.from(
//                 {
//                     length: total
//                 },
//                 (_, i) => i + 1
//             );
//         }


//         const pages = [1];


//         if (current > 4) {
//             pages.push("...");
//         }


//         for (
//             let i = Math.max(
//                 2,
//                 current - 1
//             );

//             i <= Math.min(
//                 total - 1,
//                 current + 1
//             );

//             i++
//         ) {

//             pages.push(i);
//         }


//         if (current < total - 3) {
//             pages.push("...");
//         }


//         pages.push(total);


//         return pages;
//     }


//     // ============================================================
//     // MESSAGE
//     // ============================================================

//     function showMessage(
//         text,
//         type
//     ) {

//         const el =
//             $("message");

//         el.textContent = text;

//         el.className =
//             `message ${type}`;
//     }


//     function hideMessage() {

//         const el =
//             $("message");

//         el.textContent = "";

//         el.className =
//             "message hidden";
//     }


//     function getError(error) {

//         return (
//             error?.message ||
//             "An unexpected error occurred."
//         );
//     }


//     // ============================================================
//     // HTML HELPERS
//     // ============================================================

//     function escapeHtml(value) {

//         return String(
//             value ?? ""
//         ).replace(
//             /[&<>'"]/g,
//             c => ({
//                 "&": "&amp;",
//                 "<": "&lt;",
//                 ">": "&gt;",
//                 "'": "&#39;",
//                 '"': "&quot;"
//             }[c])
//         );
//     }


//     function escapeAttr(value) {

//         return escapeHtml(value);
//     }

// })();



(() => {
    "use strict";

    const API = "/api/master/user-permission";
    const PAGE_SIZE = 10;

    let currentUserId = 0;

    // All records received from API
    let allPermissions = [];

    // Current page
    let currentPage = 1;

    const $ = id => document.getElementById(id);

    document.addEventListener("DOMContentLoaded", async () => {

        $("year").textContent = new Date().getFullYear();

        // Location is intentionally not part of User Permission.
        // User Master still keeps FK_LocationID separately.

        wireEvents();

        await loadModules();

        await loadUsers();
    });


    // ============================================================
    // EVENTS
    // ============================================================

    function wireEvents() {

        $("ddlUser").addEventListener(
            "change",
            loadPermissions
        );


        $("btnRefresh").addEventListener(
            "click",
            async () => {

                await loadUsers();

                if (currentUserId) {
                    await loadPermissions();
                }
            }
        );


        $("btnClear").addEventListener(
            "click",
            clearPermissions
        );


        $("btnSubmit").addEventListener(
            "click",
            savePermissions
        );


        // Header permission checkboxes
        $("allAdd").addEventListener(
            "change",
            e => setAll("addStatus", e.target.checked)
        );


        $("allEdit").addEventListener(
            "change",
            e => setAll("editStatus", e.target.checked)
        );


        $("allUpdate").addEventListener(
            "change",
            e => setAll("updateStatus", e.target.checked)
        );


        $("allDelete").addEventListener(
            "change",
            e => setAll("deleteStatus", e.target.checked)
        );


        $("allPlacement").addEventListener(
            "change",
            e => setAll(
                "placementSlipStatus",
                e.target.checked
            )
        );
    }


    // ============================================================
    // MODULES
    // ============================================================

    async function loadModules() {

        try {

            const response = await fetch(
                `${API}/modules`,
                {
                    cache: "no-store"
                }
            );

            if (!response.ok) {
                throw new Error(await response.text());
            }

            const modules = await response.json();

            $("moduleList").innerHTML =
                modules.map(m => `
                    <label class="module-item">

                        <input
                            type="checkbox"
                            class="module-check"
                            value="${escapeAttr(m.value)}"
                            data-module-name="${escapeAttr(m.name)}">

                        <span>
                            ${escapeHtml(m.name)}
                        </span>

                    </label>
                `).join("");


            // IMPORTANT:
            // Add filtering event to every module checkbox
            document
                .querySelectorAll(".module-check")
                .forEach(checkbox => {

                    checkbox.addEventListener(
                        "change",
                        () => {

                            currentPage = 1;

                            renderTable();
                        }
                    );

                });


        } catch (error) {

            showMessage(
                getError(error),
                "error"
            );
        }
    }


    // ============================================================
    // GET SELECTED MODULES
    // ============================================================

    function getSelectedModules() {

        return Array.from(
            document.querySelectorAll(".module-check:checked")
        ).map(checkbox => ({
            value: String(checkbox.value || "").trim(),
            name: String(
                checkbox.getAttribute("data-module-name") || ""
            ).trim().toLowerCase()
        }));
    }


    // ============================================================
    // FILTER PERMISSIONS
    // ============================================================

    function getFilteredPermissions() {

        const selectedModules = getSelectedModules();

        // No module selected => show all records.
        if (selectedModules.length === 0) {
            return allPermissions;
        }

        return allPermissions.filter(permission => {

            const pageUnderName = String(
                permission.pageUnderName || ""
            ).trim().toLowerCase();

            const parents = String(
                permission.parents || ""
            ).trim();

            const pageUnderId = String(
                permission.pageUnderId || ""
            ).trim();

            return selectedModules.some(module => {

                // Primary match: calculated Parents = module ID.
                if (
                    module.value &&
                    parents &&
                    parents === module.value
                ) {
                    return true;
                }

                // Fallback: direct PageUnderID = module ID.
                if (
                    module.value &&
                    pageUnderId &&
                    pageUnderId === module.value
                ) {
                    return true;
                }

                // Fallback: direct parent name.
                if (
                    module.name &&
                    pageUnderName === module.name
                ) {
                    return true;
                }

                // Fallback for hierarchy text.
                if (
                    module.name &&
                    (
                        pageUnderName.startsWith(`${module.name}-->`) ||
                        pageUnderName.startsWith(`${module.name} ->`) ||
                        pageUnderName.includes(`-->${module.name}`) ||
                        pageUnderName.includes(`->${module.name}`)
                    )
                ) {
                    return true;
                }

                return false;
            });
        });
    }


    // ============================================================
    // USERS
    // ============================================================

    async function loadUsers() {

        try {

            const response = await fetch(
                `${API}/users`,
                {
                    cache: "no-store"
                }
            );

            if (!response.ok) {
                throw new Error(await response.text());
            }

            const users = await response.json();

            const select = $("ddlUser");

            select.innerHTML =
                `<option value="">Select User</option>`;


            users.forEach(user => {

                const option =
                    document.createElement("option");

                option.value = user.userId;

                option.textContent =
                    user.displayName ||
                    user.userName;

                select.appendChild(option);
            });


            currentUserId = 0;

            allPermissions = [];

            currentPage = 1;

            renderTable();


        } catch (error) {

            showMessage(
                getError(error),
                "error"
            );
        }
    }


    // ============================================================
    // LOAD PERMISSIONS
    // ============================================================

    async function loadPermissions() {

        currentUserId =
            Number(
                $("ddlUser").value || 0
            );


        if (!currentUserId) {

            allPermissions = [];

            currentPage = 1;

            renderTable();

            return;
        }


        try {

            showMessage(
                "Loading permissions...",
                "success"
            );


            const response = await fetch(
                `${API}/list?userId=${currentUserId}&mode=old`,
                {
                    cache: "no-store"
                }
            );


            if (!response.ok) {

                throw new Error(
                    await response.text()
                );
            }


            allPermissions =
                await response.json();


            currentPage = 1;

            hideMessage();

            renderTable();


        } catch (error) {

            showMessage(
                getError(error),
                "error"
            );

            allPermissions = [];

            renderTable();
        }
    }


    // ============================================================
    // RENDER TABLE
    // ============================================================

    function renderTable() {

        const body =
            $("permissionTableBody");


        // IMPORTANT:
        // Use filtered records for display
        const filteredPermissions =
            getFilteredPermissions();


        const total =
            filteredPermissions.length;


        $("permissionCount").textContent =
            `${total} record${total === 1 ? "" : "s"}`;


        const totalPages =
            Math.max(
                1,
                Math.ceil(
                    total / PAGE_SIZE
                )
            );


        if (currentPage > totalPages) {
            currentPage = totalPages;
        }


        if (!total) {

            body.innerHTML = `
                <tr>
                    <td colspan="8" class="empty">
                        ${currentUserId
                    ? "No permission records found for the selected module."
                    : "Select a user to load permissions."
                }
                    </td>
                </tr>
            `;

            renderPagination();

            resetHeaderChecks();

            return;
        }


        const start =
            (currentPage - 1) *
            PAGE_SIZE;


        const page =
            filteredPermissions.slice(
                start,
                start + PAGE_SIZE
            );


        body.innerHTML =
            page.map((p, i) => `

                <tr data-page-id="${p.pageId}">

                    <td class="index-col">
                        ${start + i + 1}
                    </td>

                    <td>
                        ${escapeHtml(
                p.pageUnderName || "--"
            )}
                    </td>

                    <td>
                        ${escapeHtml(
                p.pageName || ""
            )}
                    </td>

                    ${checkCell(
                p,
                "addStatus"
            )}

                    ${checkCell(
                p,
                "editStatus"
            )}

                    ${checkCell(
                p,
                "updateStatus"
            )}

                    ${checkCell(
                p,
                "deleteStatus"
            )}

                    ${checkCell(
                p,
                "placementSlipStatus"
            )}

                </tr>

            `).join("");


        body
            .querySelectorAll(
                "input[data-page-id]"
            )
            .forEach(input => {

                input.addEventListener(
                    "change",
                    e => {

                        const item =
                            allPermissions.find(
                                x =>
                                    Number(
                                        x.pageId
                                    ) ===
                                    Number(
                                        e.target.dataset.pageId
                                    )
                            );


                        if (item) {

                            item[
                                e.target.dataset.field
                            ] =
                                e.target.checked;
                        }


                        updateHeaderChecks();
                    }
                );

            });


        renderPagination();

        updateHeaderChecks();
    }


    // ============================================================
    // CHECKBOX CELL
    // ============================================================

    function checkCell(item, field) {

        return `
            <td class="check-col">

                <div class="row-check">

                    <input
                        type="checkbox"
                        data-page-id="${item.pageId}"
                        data-field="${field}"
                        ${item[field]
                ? "checked"
                : ""
            }
                    >

                </div>

            </td>
        `;
    }


    // ============================================================
    // SELECT ALL
    // ============================================================

    function setAll(field, checked) {

        // IMPORTANT:
        // Only modify currently filtered module records
        const filteredPermissions =
            getFilteredPermissions();


        filteredPermissions.forEach(
            permission => {

                const item =
                    allPermissions.find(
                        x =>
                            Number(x.pageId) ===
                            Number(permission.pageId)
                    );


                if (item) {
                    item[field] = checked;
                }
            }
        );


        renderTable();
    }


    // ============================================================
    // HEADER CHECKBOX STATUS
    // ============================================================

    function updateHeaderChecks() {

        const filteredPermissions =
            getFilteredPermissions();


        const fields = [

            [
                "allAdd",
                "addStatus"
            ],

            [
                "allEdit",
                "editStatus"
            ],

            [
                "allUpdate",
                "updateStatus"
            ],

            [
                "allDelete",
                "deleteStatus"
            ],

            [
                "allPlacement",
                "placementSlipStatus"
            ]

        ];


        fields.forEach(
            ([id, field]) => {

                const box = $(id);


                box.checked =
                    filteredPermissions.length > 0 &&
                    filteredPermissions.every(
                        p => !!p[field]
                    );


                box.indeterminate =
                    filteredPermissions.some(
                        p => !!p[field]
                    )
                    &&
                    !box.checked;
            }
        );
    }


    // ============================================================
    // RESET HEADER
    // ============================================================

    function resetHeaderChecks() {

        [
            "allAdd",
            "allEdit",
            "allUpdate",
            "allDelete",
            "allPlacement"

        ].forEach(id => {

            $(id).checked = false;

            $(id).indeterminate = false;

        });
    }


    // ============================================================
    // SAVE
    // ============================================================

    async function savePermissions() {

        if (!currentUserId) {

            showMessage(
                "Please select a user.",
                "error"
            );

            return;
        }


        const payload = {

            userId: currentUserId,

            mode: "old",

            // IMPORTANT:
            // Save ALL permissions, not just filtered ones
            permissions:
                allPermissions.map(p => ({

                    pageId:
                        Number(p.pageId),

                    pageUnderId:
                        Number(
                            p.pageUnderId || 0
                        ),

                    addStatus:
                        !!p.addStatus,

                    editStatus:
                        !!p.editStatus,

                    updateStatus:
                        !!p.updateStatus,

                    deleteStatus:
                        !!p.deleteStatus,

                    placementSlipStatus:
                        !!p.placementSlipStatus
                }))
        };


        const button =
            $("btnSubmit");


        button.disabled = true;

        button.textContent =
            "Saving...";


        try {

            const response =
                await fetch(
                    `${API}/save`,
                    {
                        method: "POST",

                        headers: {
                            "Content-Type":
                                "application/json"
                        },

                        body:
                            JSON.stringify(
                                payload
                            )
                    }
                );


            const result =
                await response
                    .json()
                    .catch(() => ({}));


            if (!response.ok) {

                throw new Error(
                    result.message ||
                    "Unable to save permissions."
                );
            }


            showMessage(
                result.message ||
                "Information successfully saved.",
                "success"
            );


            await loadPermissions();


        } catch (error) {

            showMessage(
                getError(error),
                "error"
            );


        } finally {

            button.disabled = false;

            button.textContent =
                "Save Permissions";
        }
    }


    // ============================================================
    // CLEAR
    // ============================================================

    function clearPermissions() {

        if (!currentUserId) {
            return;
        }


        // Clear only the currently visible/filtered module
        const filteredPermissions =
            getFilteredPermissions();


        filteredPermissions.forEach(
            permission => {

                const item =
                    allPermissions.find(
                        x =>
                            Number(x.pageId) ===
                            Number(permission.pageId)
                    );


                if (item) {

                    item.addStatus = false;

                    item.editStatus = false;

                    item.updateStatus = false;

                    item.deleteStatus = false;

                    item.placementSlipStatus =
                        false;
                }
            }
        );



        renderTable();

        hideMessage();
    }


    // ============================================================
    // PAGINATION
    // ============================================================

    function renderPagination() {

        const filteredPermissions =
            getFilteredPermissions();


        const total =
            filteredPermissions.length;


        const totalPages =
            Math.ceil(
                total / PAGE_SIZE
            );


        const info =
            $("paginationInfo");


        const pagination =
            $("pagination");


        pagination.innerHTML = "";


        if (!total) {

            info.textContent =
                "Showing 0–0 of 0";

            return;
        }


        const start =
            (currentPage - 1) *
            PAGE_SIZE +
            1;


        const end =
            Math.min(
                currentPage * PAGE_SIZE,
                total
            );


        info.textContent =
            `Showing ${start}–${end} of ${total}`;


        addPageButton(
            "First",
            1,
            currentPage === 1
        );


        addPageButton(
            "Previous",
            currentPage - 1,
            currentPage === 1
        );


        getPageNumbers(
            currentPage,
            totalPages
        ).forEach(page => {

            if (page === "...") {

                const s =
                    document.createElement(
                        "span"
                    );

                s.className =
                    "page-dots";

                s.textContent =
                    "...";

                pagination.appendChild(s);

            } else {

                addPageButton(
                    String(page),
                    page,
                    false,
                    page === currentPage
                );
            }

        });


        addPageButton(
            "Next",
            currentPage + 1,
            currentPage === totalPages
        );


        addPageButton(
            "Last",
            totalPages,
            currentPage === totalPages
        );
    }


    function addPageButton(
        text,
        page,
        disabled,
        active = false
    ) {

        const b =
            document.createElement(
                "button"
            );


        b.type = "button";

        b.textContent = text;

        b.disabled = disabled;


        if (active) {
            b.classList.add("active");
        }


        b.addEventListener(
            "click",
            () => {

                currentPage = page;

                renderTable();
            }
        );


        $("pagination")
            .appendChild(b);
    }


    function getPageNumbers(
        current,
        total
    ) {

        if (total <= 7) {

            return Array.from(
                {
                    length: total
                },
                (_, i) => i + 1
            );
        }


        const pages = [1];


        if (current > 4) {
            pages.push("...");
        }


        for (
            let i = Math.max(
                2,
                current - 1
            );

            i <= Math.min(
                total - 1,
                current + 1
            );

            i++
        ) {

            pages.push(i);
        }


        if (current < total - 3) {
            pages.push("...");
        }


        pages.push(total);


        return pages;
    }


    // ============================================================
    // MESSAGE
    // ============================================================

    function showMessage(
        text,
        type
    ) {

        const el =
            $("message");

        el.textContent = text;

        el.className =
            `message ${type}`;
    }


    function hideMessage() {

        const el =
            $("message");

        el.textContent = "";

        el.className =
            "message hidden";
    }


    function getError(error) {

        return (
            error?.message ||
            "An unexpected error occurred."
        );
    }


    // ============================================================
    // HTML HELPERS
    // ============================================================

    function escapeHtml(value) {

        return String(
            value ?? ""
        ).replace(
            /[&<>'"]/g,
            c => ({
                "&": "&amp;",
                "<": "&lt;",
                ">": "&gt;",
                "'": "&#39;",
                '"': "&quot;"
            }[c])
        );
    }


    function escapeAttr(value) {

        return escapeHtml(value);
    }

})();