// =====================================================
// PAGINATION
// =====================================================

const pageSize = 10;

let currentPage = 1;

let allMenuRecords = [];


const apiBase = "/api/master/menu";

const $ = id => document.getElementById(id);


// ============================================================
// PAGE LOAD
// ============================================================

document.addEventListener("DOMContentLoaded", async function () {

    bindEvents();

    await loadParentMenus();

    await loadMenus();

    clearForm();

});


// ============================================================
// EVENTS
// ============================================================

function bindEvents() {

    const btnSave = $("btnSave");
    const btnCancel = $("btnCancel");
    const btnNew = $("btnNew");
    const btnRefresh = $("btnRefresh");

    if (btnSave) {
        btnSave.addEventListener("click", saveMenu);
    }

    if (btnCancel) {
        btnCancel.addEventListener("click", clearForm);
    }

    if (btnNew) {
        btnNew.addEventListener("click", clearForm);
    }

    if (btnRefresh) {
        btnRefresh.addEventListener("click", loadMenus);
    }
}


// ============================================================
// LOAD PARENT MENUS
// ============================================================

async function loadParentMenus() {

    const dropdown = $("goesUnder");

    if (!dropdown) {
        return;
    }

    try {

        dropdown.innerHTML =
            `<option value="0">-- Select --</option>`;

        const response = await fetch(
            `${apiBase}/parents`,
            {
                method: "GET",
                credentials: "include"
            }
        );

        if (!response.ok) {

            throw new Error(
                `HTTP ${response.status}`
            );

        }

        const result = await response.json();

        const data =
            Array.isArray(result)
                ? result
                : Array.isArray(result.data)
                    ? result.data
                    : [];

        data.forEach(item => {

            const id =
                item.pageId ??
                item.PageId ??
                item.pkPageID ??
                item.PK_PageID;

            const pageName =
                item.pageName ??
                item.PageName ??
                item.page_Name ??
                item.Page_Name ??
                "";

            const underName =
                item.pageUnderName ??
                item.PageUnderName ??
                item.page_UnderName ??
                item.Page_UnderName ??
                "";

            if (!id) {
                return;
            }

            const option =
                document.createElement("option");

            option.value = id;

            option.textContent =
                underName &&
                    underName !== "-- Select --"
                    ? `${underName} --> ${pageName}`
                    : pageName;

            dropdown.appendChild(option);

        });

    }
    catch (error) {

        console.error(
            "Error loading parent menus:",
            error
        );

        showMessage(
            "Unable to load parent menus.",
            "error"
        );
    }
}


// ============================================================
// LOAD MENU LIST
// ============================================================

async function loadMenus() {

    const tbody = $("menuTableBody");

    if (!tbody) {
        return;
    }

    tbody.innerHTML = `
        <tr>
            <td colspan="8" class="empty">
                Loading...
            </td>
        </tr>
    `;

    try {

        const response = await fetch(
            `${apiBase}/list`,
            {
                method: "GET",
                credentials: "include"
            }
        );

        if (!response.ok) {

            throw new Error(
                `HTTP ${response.status}`
            );

        }

        const result = await response.json();

        const data =
            Array.isArray(result)
                ? result
                : Array.isArray(result.data)
                    ? result.data
                    : [];

        // renderMenuTable(data);


        allMenuRecords = data;
            // Array.isArray(result.data)
            //     ? result.data
            //     : [];


        currentPage = 1;

        renderMenuTable(data);

    }
    catch (error) {

        console.error(
            "Error loading menus:",
            error
        );

        tbody.innerHTML = `
            <tr>
                <td colspan="8" class="empty error">
                    Unable to load menu data.
                </td>
            </tr>
        `;

        showMessage(
            "Unable to load menu data.",
            "error"
        );
    }
}


// ============================================================
// RENDER MENU TABLE
// ============================================================

function renderMenuTable(data) {

    const tbody = $("menuTableBody");

    tbody.innerHTML = "";

    if (!data || data.length === 0) {

        tbody.innerHTML = `
            <tr>
                <td colspan="8" class="empty">
                    No menu data found.
                </td>
            </tr>
        `;

        return;
    }


    data.forEach((item, index) => {

        const pageId =
            item.pageId ??
            item.PageId ??
            item.pkPageID ??
            item.PK_PageID ??
            0;

        const pageName =
            item.pageName ??
            item.PageName ??
            item.page_Name ??
            item.Page_Name ??
            "";

        const pageUrl =
            item.pageUrl ??
            item.PageUrl ??
            item.page_URL ??
            item.Page_URL ??
            "";

        const pageUnderName =
            item.pageUnderName ??
            item.PageUnderName ??
            item.page_UnderName ??
            item.Page_UnderName ??
            "--";

        const pageStage =
            item.pageStage ??
            item.PageStage ??
            item.page_Stage ??
            item.Page_Stage ??
            0;

        const orderPlace =
            item.pagePlaceOrder ??
            item.PagePlaceOrder ??
            item.page_PlaceOrder ??
            item.Page_PlaceOrder ??
            0;

        const displayAll =
            item.pageDisplayAll ??
            item.PageDisplayAll ??
            item.page_DisplayAll ??
            item.Page_DisplayAll ??
            0;


        const tr =
            document.createElement("tr");


        tr.innerHTML = `

            <td>
                ${index + 1}
            </td>

            <td>
                ${escapeHtml(
            pageUnderName === "-- Select --"
                ? "--"
                : pageUnderName
        )}
            </td>

            <td>
                ${escapeHtml(pageName)}
            </td>

            <td>
                ${pageStage}
            </td>

            <td>
                ${escapeHtml(pageUrl)}
            </td>

            <td>
                ${orderPlace}
            </td>

            <td>
                ${Number(displayAll) === 1
                ? "Yes"
                : "No"
            }
            </td>

            <td>

                <button
                    type="button"
                    class="btn secondary btn-edit"
                    data-id="${pageId}">
                    Edit
                </button>

            </td>

        `;


        const editButton =
            tr.querySelector(".btn-edit");


        if (editButton) {

            editButton.addEventListener(
                "click",
                function () {

                    editMenu(pageId);

                }
            );

        }


        tbody.appendChild(tr);

    });
}


// ============================================================
// EDIT MENU
// ============================================================

async function editMenu(pageId) {

    if (!pageId) {
        return;
    }

    try {

        const response = await fetch(
            `${apiBase}/${pageId}`,
            {
                method: "GET",
                credentials: "include"
            }
        );

        if (!response.ok) {

            throw new Error(
                `HTTP ${response.status}`
            );

        }

        const result = await response.json();

        const x =
            result.data ??
            result;


        $("pageId").value =
            x.pageId ??
            x.PageId ??
            x.pkPageID ??
            x.PK_PageID ??
            "";


        $("pageName").value =
            x.pageName ??
            x.PageName ??
            x.page_Name ??
            x.Page_Name ??
            "";


        $("pageUrl").value =
            x.pageUrl ??
            x.PageUrl ??
            x.page_URL ??
            x.Page_URL ??
            "";


        $("goesUnder").value =
            String(
                x.pageUnderId ??
                x.PageUnderId ??
                x.page_UnderID ??
                x.Page_UnderID ??
                0
            );


        $("stage").value =
            String(
                x.pageStage ??
                x.PageStage ??
                x.page_Stage ??
                x.Page_Stage ??
                0
            );


        $("orderPlace").value =
            String(
                x.pagePlaceOrder ??
                x.PagePlaceOrder ??
                x.page_PlaceOrder ??
                x.Page_PlaceOrder ??
                ""
            );


        $("displayAll").checked =
            Number(
                x.pageDisplayAll ??
                x.PageDisplayAll ??
                x.page_DisplayAll ??
                x.Page_DisplayAll ??
                0
            ) === 1;


        $("btnSave").textContent =
            "Update Menu";


        window.scrollTo({
            top: 0,
            behavior: "smooth"
        });

    }
    catch (error) {

        console.error(
            "Error loading menu:",
            error
        );

        showMessage(
            "Unable to load menu details.",
            "error"
        );
    }
}


// ============================================================
// SAVE / UPDATE
// ============================================================

async function saveMenu() {

    const pageId =
        $("pageId").value.trim();


    const pageName =
        $("pageName").value.trim();


    const pageUrl =
        $("pageUrl").value.trim();


    const underId =
        Number(
            $("goesUnder").value || 0
        );


    const underSelect =
        $("goesUnder");


    const underName =
        underSelect.selectedIndex >= 0
            ? underSelect.options[
                underSelect.selectedIndex
            ].text.trim()
            : "-- Select --";


    const stage =
        Number(
            $("stage").value || 0
        );


    const orderPlace =
        Number(
            $("orderPlace").value || 0
        );


    const displayAll =
        $("displayAll").checked
            ? 1
            : 0;


    // ========================================================
    // VALIDATION
    // ========================================================

    if (!pageName) {

        showMessage(
            "Page Name is required.",
            "error"
        );

        $("pageName").focus();

        return;
    }


    if (orderPlace <= 0) {

        showMessage(
            "Please select Order Place.",
            "error"
        );

        $("orderPlace").focus();

        return;
    }


    if (stage <= 0) {

        showMessage(
            "Please select Page Stage.",
            "error"
        );

        $("stage").focus();

        return;
    }


    // ========================================================
    // PAYLOAD
    // ========================================================

    const payload = {

        pageId:
            pageId
                ? Number(pageId)
                : null,

        pageName:
            pageName,

        pageUrl:
            pageUrl || "Default.aspx",

        pageUnderId:
            underId,

        pageUnderName:
            underName,

        pageStage:
            stage,

        pagePlaceOrder:
            orderPlace,

        pageDisplayAll:
            displayAll

    };


    console.log(
        "Menu Payload:",
        payload
    );


    try {

        const isEdit =
            !!pageId;


        const url =
            isEdit
                ? `${apiBase}/${pageId}`
                : apiBase;


        const method =
            isEdit
                ? "PUT"
                : "POST";


        const response =
            await fetch(
                url,
                {
                    method: method,

                    headers: {
                        "Content-Type":
                            "application/json"
                    },

                    credentials: "include",

                    body:
                        JSON.stringify(payload)
                }
            );


        const result =
            await response.json()
                .catch(() => null);


        if (!response.ok) {

            throw new Error(
                result?.message ||
                result?.error ||
                `HTTP ${response.status}`
            );

        }


        showMessage(
            isEdit
                ? "Menu updated successfully."
                : "Menu created successfully.",
            "success"
        );


        clearForm();

        await loadParentMenus();

        await loadMenus();

    }
    catch (error) {

        console.error(
            "Save Menu Error:",
            error
        );

        showMessage(
            error.message ||
            "Unable to save menu.",
            "error"
        );
    }
}


// ============================================================
// CLEAR FORM
// ============================================================

function clearForm() {

    $("pageId").value = "";

    $("pageName").value = "";

    $("pageUrl").value = "";

    $("goesUnder").value = "0";

    $("stage").value = "0";

    $("orderPlace").value = "";

    $("displayAll").checked = false;


    $("btnSave").textContent =
        "Save Menu";
}


// ============================================================
// MESSAGE
// ============================================================

function showMessage(message, type) {

    const element =
        $("message");

    if (!element) {
        return;
    }


    element.textContent =
        message;


    element.classList.remove(
        "hidden",
        "success",
        "error"
    );


    element.classList.add(
        type === "success"
            ? "success"
            : "error"
    );


    setTimeout(
        function () {

            element.classList.add(
                "hidden"
            );

        },
        4000
    );
}


// ============================================================
// HTML ENCODE
// ============================================================

function escapeHtml(value) {

    if (value === null ||
        value === undefined) {

        return "";
    }


    return String(value)
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#039;");
}


// =====================================================
// PAGINATION - RENDER
// =====================================================

function renderMenuTable() {

    const body = $("menuTableBody");

    if (!body) {
        return;
    }


    const totalRecords = allMenuRecords.length;

    const totalPages =
        Math.ceil(totalRecords / pageSize);


    // No records

    if (totalRecords === 0) {

        body.innerHTML = `
            <tr>
                <td colspan="8" class="empty">
                    No menu records found.
                </td>
            </tr>
        `;

        renderPagination();

        return;
    }


    // Make sure current page is valid

    if (currentPage > totalPages) {

        currentPage = totalPages;

    }

    if (currentPage < 1) {

        currentPage = 1;

    }


    // Starting index

    const startIndex =
        (currentPage - 1) * pageSize;


    // Ending index

    const endIndex =
        Math.min(
            startIndex + pageSize,
            totalRecords
        );


    // Records for current page

    const pageRecords =
        allMenuRecords.slice(
            startIndex,
            endIndex
        );


    body.innerHTML =
        pageRecords.map(
            function (x, index) {

                const rowNumber =
                    startIndex + index + 1;


                const pageId =
                    x.pageId ??
                    x.PK_PageID ??
                    x.id ??
                    "";


                const pageUnderName =
                    x.pageUnderName ??
                    x.PageUnderName ??
                    "--";


                const pageName =
                    x.pageName ??
                    x.PageName ??
                    "";


                const pageStage =
                    x.pageStage ??
                    x.PageStage ??
                    "";


                const pageUrl =
                    x.pageUrl ??
                    x.PageURL ??
                    "";


                const pagePlaceOrder =
                    x.pagePlaceOrder ??
                    x.PagePlaceOrder ??
                    "";


                const pageDisplayAll =
                    x.pageDisplayAll ??
                    x.PageDisplayAll ??
                    0;


                return `

                    <tr>

                        <td>
                            ${rowNumber}
                        </td>


                        <td>
                            ${escapeHtml(pageUnderName)}
                        </td>


                        <td>
                            ${escapeHtml(pageName)}
                        </td>


                        <td>
                            ${escapeHtml(pageStage)}
                        </td>


                        <td>
                            ${escapeHtml(pageUrl)}
                        </td>


                        <td>
                            ${escapeHtml(pagePlaceOrder)}
                        </td>


                        <td>
                            ${Number(pageDisplayAll) === 1
                        ? "Yes"
                        : "No"}
                        </td>


                        <td>

                            <button
                                type="button"
                                class="btn secondary"
                                onclick="editMenu(${pageId})">

                                Edit

                            </button>

                        </td>

                    </tr>

                `;

            }
        ).join("");


    renderPagination();
}

// =====================================================
// PAGINATION - BUTTONS
// =====================================================

function renderPagination() {

    const pagination =
        $("pagination");

    const info =
        $("paginationInfo");


    if (!pagination) {
        return;
    }


    const totalRecords =
        allMenuRecords.length;


    const totalPages =
        Math.ceil(
            totalRecords / pageSize
        );


    pagination.innerHTML = "";


    if (totalRecords === 0) {

        if (info) {

            info.textContent =
                "Showing 0–0 of 0";

        }

        return;
    }


    const startRecord =
        ((currentPage - 1) * pageSize) + 1;


    const endRecord =
        Math.min(
            currentPage * pageSize,
            totalRecords
        );


    if (info) {

        info.textContent =
            `Showing ${startRecord}–${endRecord} of ${totalRecords}`;

    }


    // First

    const firstButton =
        createPaginationButton(
            "First",
            1,
            currentPage === 1
        );

    pagination.appendChild(firstButton);


    // Previous

    const previousButton =
        createPaginationButton(
            "Previous",
            currentPage - 1,
            currentPage === 1
        );

    pagination.appendChild(previousButton);


    // Page numbers

    const pages =
        getPageNumbers(
            currentPage,
            totalPages
        );


    pages.forEach(
        function (page) {

            if (page === "...") {

                const dots =
                    document.createElement("span");

                dots.className =
                    "page-dots";

                dots.textContent =
                    "...";

                pagination.appendChild(dots);

                return;
            }


            const button =
                createPageNumberButton(
                    page,
                    currentPage === page
                );


            pagination.appendChild(button);

        }
    );


    // Next

    const nextButton =
        createPaginationButton(
            "Next",
            currentPage + 1,
            currentPage === totalPages
        );

    pagination.appendChild(nextButton);


    // Last

    const lastButton =
        createPaginationButton(
            "Last",
            totalPages,
            currentPage === totalPages
        );

    pagination.appendChild(lastButton);
}


// =====================================================
// PAGINATION - CREATE BUTTON
// =====================================================

function createPaginationButton(
    text,
    page,
    disabled
) {

    const button =
        document.createElement("button");


    button.type =
        "button";


    button.textContent =
        text;


    button.disabled =
        disabled;


    button.addEventListener(
        "click",
        function () {

            if (disabled) {
                return;
            }


            currentPage =
                page;


            renderMenuTable();


            // Scroll to table

            const table =
                document.querySelector(".menu-list-card");


            if (table) {

                table.scrollIntoView({
                    behavior: "smooth",
                    block: "start"
                });

            }

        }
    );


    return button;
}



// =====================================================
// PAGE NUMBER BUTTON
// =====================================================

function createPageNumberButton(
    page,
    active
) {

    const button =
        document.createElement("button");


    button.type =
        "button";


    button.textContent =
        page;


    if (active) {

        button.classList.add(
            "active"
        );

    }


    button.addEventListener(
        "click",
        function () {

            currentPage =
                page;


            renderMenuTable();

        }
    );


    return button;
}



// =====================================================
// PAGE NUMBER RANGE
// =====================================================

function getPageNumbers(
    current,
    total
) {

    const pages = [];


    if (total <= 7) {

        for (
            let i = 1;
            i <= total;
            i++
        ) {

            pages.push(i);

        }

        return pages;
    }


    // First pages

    pages.push(1);


    if (current > 4) {

        pages.push("...");

    }


    const start =
        Math.max(
            2,
            current - 1
        );


    const end =
        Math.min(
            total - 1,
            current + 1
        );


    for (
        let i = start;
        i <= end;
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
