async function loadDynamicMenu() {
    const userId =
        sessionStorage.getItem("loginId") ||
        sessionStorage.getItem("OTPUserID");

    const menuContainer =
        document.getElementById("dynamicMenu");

    if (!menuContainer) {
        return;
    }

    if (!userId) {
        window.location.href = "/AdminLogin.html";
        return;
    }

    try {
        // const response = await fetch(
        //     `/api/menu?userId=${encodeURIComponent(userId)}`
        // ); hz

        const token = sessionStorage.getItem("authToken");

        const response = await fetch(
            `/api/menu?userId=${encodeURIComponent(userId)}`,
            {
                headers: {
                    "Authorization": `Bearer ${token}`
                }
            }
        );

        if (!response.ok) {
            console.error(
                "Menu API failed:",
                response.status
            );
            return;
        }

        const result = await response.json();

        if (!result.success) {
            console.error(result.message);
            return;
        }

        // Keep Home.
        menuContainer.innerHTML = `
            <a href="/Default.html"
               class="menu-item active">
                Home
            </a>
        `;

        (result.data || []).forEach(menu => {
            menuContainer.appendChild(
                createMenuElement(menu)
            );
        });
    }
    catch (error) {
        console.error(
            "Unable to load dynamic menu:",
            error
        );
    }
}

function createMenuElement(menu) {
    const wrapper =
        document.createElement("div");

    wrapper.className = "menu-dropdown";

    const link =
        document.createElement("a");

    link.className = "menu-item";
    link.textContent = menu.pageName;
    link.href = convertPageUrl(menu.pageUrl);

    wrapper.appendChild(link);

    if (menu.children &&
        menu.children.length > 0) {

        const submenu =
            document.createElement("div");

        submenu.className = "submenu";

        menu.children.forEach(child => {
            const childLink =
                document.createElement("a");

            childLink.textContent =
                child.pageName;

            childLink.href =
                convertPageUrl(child.pageUrl);

            submenu.appendChild(childLink);
        });

        wrapper.appendChild(submenu);
    }

    return wrapper;
}

function convertPageUrl(pageUrl) {
    if (!pageUrl) {
        return "#";
    }

    // Existing DB URLs can be ~/SomePage.aspx.
    return pageUrl
        .replace(/^~\//, "/")
        .replace(/^~/, "/");
}

document.addEventListener(
    "DOMContentLoaded",
    function () {
        loadDynamicMenu();
    }
);
