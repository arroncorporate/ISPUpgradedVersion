// const apiBase = "/api/master/user";

// const $ = id => document.getElementById(id);

// document.addEventListener("DOMContentLoaded", async () => {
//     bindEvents();
//     await loadLocations();
//     await loadUnderAccounts();
//     await loadUsers();
// });

// function bindEvents() {
//     $("btnSave").addEventListener("click", saveUser);
//     $("btnCancel").addEventListener("click", clearForm);
//     $("btnNew").addEventListener("click", clearForm);
//     $("btnRefresh").addEventListener("click", loadUsers);
//     $("locationId").addEventListener("change", loadUnderAccounts);
// }

// async function loadLocations() {
//     try {
//         const response = await fetch(`${apiBase}/locations`);
//         if (!response.ok) throw new Error("Unable to load locations.");

//         const data = await response.json();
//         $("locationId").innerHTML = data.map(x =>
//             `<option value="${x.locationId}">${escapeHtml(x.locationName)}</option>`
//         ).join("");

//         const savedLocation = sessionStorage.getItem("LocationID") ||
//                               sessionStorage.getItem("TempLocation");
//         if (savedLocation) $("locationId").value = savedLocation;
//     } catch (e) {
//         showMessage(e.message, false);
//     }
// }

// async function loadUnderAccounts() {
//     const locationId = $("locationId").value || 1;

//     try {
//         const response = await fetch(`${apiBase}/under-accounts?locationId=${encodeURIComponent(locationId)}`);
//         if (!response.ok) throw new Error("Unable to load under accounts.");

//         const data = await response.json();
//         $("underAccountId").innerHTML =
//             `<option value="0">Select</option>` +
//             data.map(x =>
//                 `<option value="${x.userId}">${escapeHtml(x.userName)} (${escapeHtml(x.userTypeName)})</option>`
//             ).join("");
//     } catch (e) {
//         showMessage(e.message, false);
//     }
// }

// async function loadUsers() {
//     const locationId = $("locationId").value || 1;

//     try {
//         const response = await fetch(`${apiBase}/list?locationId=${encodeURIComponent(locationId)}`);
//         if (!response.ok) throw new Error("Unable to load users.");

//         const data = await response.json();
//         const body = $("userTableBody");

//         if (!data.length) {
//             body.innerHTML = `<tr><td colspan="9" class="empty">No users found.</td></tr>`;
//             return;
//         }

//         body.innerHTML = data.map(x => `
//             <tr>
//                 <td>${x.userId}</td>
//                 <td>${escapeHtml(x.userName)}</td>
//                 <td>${escapeHtml(x.jobRole)}</td>
//                 <td>${escapeHtml(x.mobile)}</td>
//                 <td>${escapeHtml(x.email)}</td>
//                 <td>${escapeHtml(x.userTypeName)}</td>
//                 <td>${escapeHtml(x.underAccount)}</td>
//                 <td>${escapeHtml(x.location)}</td>
//                 <td>
//                     <button class="btn secondary" onclick="editUser(${x.userId})">Edit</button>
//                     <button class="btn danger" onclick="deleteUser(${x.userId})">Delete</button>
//                 </td>
//             </tr>
//         `).join("");
//     } catch (e) {
//         showMessage(e.message, false);
//     }
// }

// async function editUser(id) {
//     try {
//         const response = await fetch(`${apiBase}/${id}`, {
//             headers: currentHeaders()
//         });

//         if (!response.ok) {
//             const error = await response.json().catch(() => ({}));
//             throw new Error(error.message || "Unable to load user.");
//         }

//         const x = await response.json();

//         $("userId").value = x.userId || "";
//         $("userName").value = x.userName || "";
//         $("password").value = "";
//         $("firstName").value = x.firstName || "";
//         $("middleName").value = x.middleName || "";
//         $("lastName").value = x.lastName || "";
//         $("email").value = x.email || "";
//         $("mobile").value = x.mobile || "";
//         $("phone").value = x.phone || "";
//         $("dob").value = toDateInput(x.dob);
//         $("gender").value = x.gender || "";
//         $("department").value = x.department || "";
//         $("jobRole").value = x.jobRole || "";
//         $("joinDate").value = toDateInput(x.joinDate);
//         $("userTypeId").value = x.userTypeId || 0;
//         $("userTypeName").value = x.userTypeName || "";
//         $("address").value = x.address || "";
//         $("securityQuestion").value = x.securityQuestion || "";
//         $("securityAnswer").value = x.securityAnswer || "";
//         $("note").value = x.note || "";
//         $("locationId").value = x.locationId || $("locationId").value;

//         await loadUnderAccounts();
//         $("underAccountId").value = x.underAccountId || 0;

//         $("btnSave").textContent = "Update User";
//         $("passwordHint").textContent = "(leave blank to keep current password)";
//         window.scrollTo({ top: 0, behavior: "smooth" });
//     } catch (e) {
//         showMessage(e.message, false);
//     }
// }

// async function saveUser() {
//     const id = $("userId").value;
//     const payload = {
//         userId: id ? Number(id) : null,
//         userName: $("userName").value.trim(),
//         password: $("password").value,
//         firstName: $("firstName").value.trim(),
//         middleName: $("middleName").value.trim(),
//         lastName: $("lastName").value.trim(),
//         address: $("address").value.trim(),
//         phone: $("phone").value.trim(),
//         mobile: $("mobile").value.trim(),
//         email: $("email").value.trim(),
//         dob: toApiDate($("dob").value),
//         gender: $("gender").value,
//         department: $("department").value.trim(),
//         jobRole: $("jobRole").value.trim(),
//         joinDate: toApiDate($("joinDate").value),
//         note: $("note").value.trim(),
//         securityQuestion: $("securityQuestion").value.trim(),
//         securityAnswer: $("securityAnswer").value.trim(),
//         userTypeId: Number($("userTypeId").value || 0),
//         userTypeName: $("userTypeName").value.trim(),
//         underAccountId: Number($("underAccountId").value || 0),

//         // IMPORTANT
//         locationId: getLocationId()
//     };


//     if (!payload.userName) {
//         showMessage("Username is required.", false);
//         return;
//     }

//     try {
//         const response = await fetch(id ? `${apiBase}/${id}` : apiBase, {
//             method: id ? "PUT" : "POST",
//             headers: {
//                 "Content-Type": "application/json",
//                 ...currentHeaders()
//             },
//             body: JSON.stringify(payload)
//         });

//         const result = await response.json().catch(() => ({}));

//         if (!response.ok) {
//             throw new Error(result.message || "Unable to save user.");
//         }

//         showMessage(result.message || "Saved successfully.", true);
//         clearForm();
//         await loadUnderAccounts();
//         await loadUsers();
//     } catch (e) {
//         showMessage(e.message, false);
//     }
// }

// function getLocationId() {
//     const selectedLocation = $("locationId").value;

//     if (selectedLocation && Number(selectedLocation) > 0) {
//         return Number(selectedLocation);
//     }

//     const sessionLocation =
//         sessionStorage.getItem("LocationID") ||
//         sessionStorage.getItem("TempLocation");

//     if (sessionLocation && Number(sessionLocation) > 0) {
//         return Number(sessionLocation);
//     }

//     return 0;
// }

// async function deleteUser(id) {
//     if (!confirm("Are you sure you want to delete this user?")) return;

//     try {
//         const response = await fetch(`${apiBase}/${id}`, {
//             method: "DELETE",
//             headers: currentHeaders()
//         });

//         const result = await response.json().catch(() => ({}));

//         if (!response.ok) {
//             throw new Error(result.message || "Unable to delete user.");
//         }

//         showMessage(result.message || "User deleted successfully.", true);
//         await loadUsers();
//     } catch (e) {
//         showMessage(e.message, false);
//     }
// }

// function clearForm() {
//     document.querySelectorAll("input, textarea").forEach(el => {
//         if (el.id !== "userTypeId") el.value = "";
//     });

//     $("userTypeId").value = 0;
//     $("gender").value = "";
//     $("underAccountId").value = 0;

//     const savedLocation = sessionStorage.getItem("LocationID") ||
//                           sessionStorage.getItem("TempLocation");
//     if (savedLocation) $("locationId").value = savedLocation;

//     $("btnSave").textContent = "Save User";
//     $("passwordHint").textContent = "(required for new user)";
//     hideMessage();
// }

// function currentHeaders() {
//     const loginId = sessionStorage.getItem("loginId") ||
//                     sessionStorage.getItem("OTPUserID");

//     return loginId ? { "X-Login-Id": loginId } : {};
// }

// function toDateInput(value) {
//     if (!value) return "";
//     const parts = value.split("/");
//     if (parts.length === 3) return `${parts[2]}-${parts[1].padStart(2,"0")}-${parts[0].padStart(2,"0")}`;
//     return value.substring(0, 10);
// }

// function toApiDate(value) {
//     if (!value) return "";
//     const parts = value.split("-");
//     return parts.length === 3 ? `${parts[2]}/${parts[1]}/${parts[0]}` : value;
// }

// function showMessage(message, success) {
//     const el = $("message");
//     el.textContent = message;
//     el.className = `message ${success ? "success" : "error"}`;
// }

// function hideMessage() {
//     $("message").className = "message hidden";
// }

// function escapeHtml(value) {
//     return String(value ?? "")
//         .replaceAll("&", "&amp;")
//         .replaceAll("<", "&lt;")
//         .replaceAll(">", "&gt;")
//         .replaceAll('"', "&quot;")
//         .replaceAll("'", "&#039;");
// }


const apiBase = "/api/master/user";

const $ = id => document.getElementById(id);

document.addEventListener("DOMContentLoaded", async () => {
    bindEvents();

    await loadLocations();
    await loadInsuranceCompanies();
    await loadUnderAccounts();
    await loadUsers();
});

function bindEvents() {
    $("btnSave").addEventListener("click", saveUser);
    $("btnCancel").addEventListener("click", clearForm);
    $("btnNew").addEventListener("click", clearForm);
    $("btnRefresh").addEventListener("click", loadUsers);
    $("locationId").addEventListener("change", async () => {
        await loadUnderAccounts();
        await loadUsers();
    });

    $("userTypeId").addEventListener("change", toggleInsuranceCompany);

    // Mobile and Phone: digits only, maximum 10 digits
    ["mobile", "phone"].forEach(id => {
        const input = $(id);
        if (input) {
            input.setAttribute("maxlength", "10");
            input.setAttribute("inputmode", "numeric");
            input.setAttribute("pattern", "[0-9]{10}");
            input.addEventListener("input", function () {
                this.value = this.value.replace(/\D/g, "").slice(0, 10);
            });
        }
    });
}

function toggleInsuranceCompany() {
    const userTypeId = Number($("userTypeId").value || 0);

    const companyGroup = $("insuranceCompanyGroup");

    if (companyGroup) {
        companyGroup.style.display =
            userTypeId === 7 ? "block" : "none";
    }
}


// =====================================================
// LOCATION
// =====================================================

// async function loadLocations() {
//     try {
//         const response = await fetch(`${apiBase}/locations`);

//         if (!response.ok) {
//             throw new Error("Unable to load locations.");
//         }

//         const data = await response.json();

//         const locationDropdown = $("locationId");

//         locationDropdown.innerHTML =
//             `<option value="">Select Location</option>` +
//             data.map(x => {
//                 const locationId = x.locationId ?? x.LocationId ?? x.locationID;
//                 const locationName = x.locationName ?? x.LocationName ?? "";

//                 return `
//                     <option value="${locationId}">
//                         ${escapeHtml(locationName)}
//                     </option>
//                 `;
//             }).join("");

//         // First preference:
//         // Location saved during login
//         const savedLocation =
//             sessionStorage.getItem("LocationID") ||
//             sessionStorage.getItem("TempLocation");

//         if (savedLocation && Number(savedLocation) > 0) {

//             const exists = Array.from(locationDropdown.options)
//                 .some(option => Number(option.value) === Number(savedLocation));

//             if (exists) {
//                 locationDropdown.value = String(savedLocation);
//             }
//         }

//         // If no session location was found and only one
//         // location exists, select that location automatically.
//         if (!locationDropdown.value && data.length === 1) {

//             const onlyLocation =
//                 data[0].locationId ??
//                 data[0].LocationId ??
//                 data[0].locationID;

//             if (onlyLocation && Number(onlyLocation) > 0) {
//                 locationDropdown.value = String(onlyLocation);
//             }
//         }

//         console.log(
//             "Selected Location ID:",
//             locationDropdown.value
//         );

//     } catch (e) {
//         showMessage(e.message, false);
//     }
// }


// =====================================================
// GET CURRENT LOCATION
// =====================================================

async function loadLocations() {

    try {

        // const response =
        //     await fetch(`${apiBase}/locations`);
        const response = await fetch(`${apiBase}/locations`, {
            headers: currentHeaders(),
            cache: "no-store"
        });

        if (!response.ok) {
            throw new Error(
                "Unable to load locations."
            );
        }

        const result =
            await response.json();

        console.log(
            "Location API Response:",
            result
        );

        const data =
            Array.isArray(result)
                ? result
                : Array.isArray(result.data)
                    ? result.data
                    : [];

        const dropdown =
            $("locationId");

        dropdown.innerHTML =
            `<option value="">Select Location</option>`;

        data.forEach(x => {

            const locationId =
                x.locationId ??
                x.LocationId ??
                x.locationID;

            const locationName =
                x.locationName ??
                x.LocationName ??
                "";

            const option =
                document.createElement("option");

            option.value =
                locationId;

            option.textContent =
                locationName;

            dropdown.appendChild(option);
        });

        const savedLocation =
            sessionStorage.getItem("LocationID") ||
            sessionStorage.getItem("TempLocation");

        console.log(
            "Session Location:",
            savedLocation
        );

        if (
            savedLocation &&
            Number(savedLocation) > 0
        ) {

            dropdown.value =
                String(savedLocation);
        }

        // If there is only one location,
        // automatically select it.
        if (
            !dropdown.value &&
            data.length === 1
        ) {

            const locationId =
                data[0].locationId ??
                data[0].LocationId ??
                data[0].locationID;

            dropdown.value =
                String(locationId);
        }

        console.log(
            "Final Selected Location:",
            dropdown.value
        );

    } catch (e) {

        console.error(
            "Location Error:",
            e
        );

        showMessage(
            e.message,
            false
        );
    }
}

async function loadInsuranceCompanies() {
    try {
        const response = await fetch(
            `${apiBase}/insurance-companies`,
            {
                headers: currentHeaders(),
                cache: "no-store"
            }
        );

        if (!response.ok) {
            throw new Error("Unable to load insurance companies.");
        }

        const companies = await response.json();

        const dropdown = $("insuranceCompanyId");

        dropdown.innerHTML =
            `<option value="">Select Insurance Company</option>`;

        companies.forEach(company => {
            const option = document.createElement("option");

            option.value =
                company.insCompanyId ??
                company.InsCompanyId;

            option.textContent =
                company.insCompanyName ??
                company.InsCompanyName;

            dropdown.appendChild(option);
        });

    } catch (e) {
        console.error("Insurance Company Error:", e);
        showMessage(e.message, false);
    }
}
function getLocationId() {

    // First get selected dropdown value
    const selectedLocation = $("locationId").value;

    if (
        selectedLocation &&
        Number(selectedLocation) > 0
    ) {
        return Number(selectedLocation);
    }

    // Otherwise check login session
    const sessionLocation =
        sessionStorage.getItem("LocationID") ||
        sessionStorage.getItem("TempLocation");

    if (
        sessionLocation &&
        Number(sessionLocation) > 0
    ) {
        return Number(sessionLocation);
    }

    return 0;
}


// =====================================================
// UNDER ACCOUNT
// =====================================================

// async function loadUnderAccounts() {

//     const locationId = getLocationId();

//     if (!locationId || locationId <= 0) {
//         $("underAccountId").innerHTML =
//             `<option value="0">Select</option>`;

//         return;
//     }

//     try {

//         const response = await fetch(
//             `${apiBase}/under-accounts?locationId=${encodeURIComponent(locationId)}`
//         );

//         if (!response.ok) {
//             throw new Error("Unable to load under accounts.");
//         }

//         const data = await response.json();

//         $("underAccountId").innerHTML =
//             `<option value="0">Select</option>` +
//             data.map(x =>
//                 `<option value="${x.userId}">
//                     ${escapeHtml(x.userName)}
//                     (${escapeHtml(x.userTypeName)})
//                 </option>`
//             ).join("");

//     } catch (e) {

//         showMessage(e.message, false);
//     }
// }



async function loadUnderAccounts() {

    const locationId = getLocationId();

    console.log("Loading Under Accounts for Location:", locationId);

    if (!locationId || locationId <= 0) {
        $("underAccountId").innerHTML =
            `<option value="0">Select</option>`;

        console.warn("No valid Location ID found.");
        return;
    }

    try {

        const response = await fetch(
            `${apiBase}/under-accounts?locationId=${encodeURIComponent(locationId)}`,
            {
                headers: currentHeaders()
            }
        );

        if (!response.ok) {
            throw new Error("Unable to load under accounts.");
        }

        const result = await response.json();

        console.log("Under Account API Response:", result);

        // Support both:
        // [ {...}, {...} ]
        // and:
        // { success: true, data: [...] }

        const data = Array.isArray(result)
            ? result
            : Array.isArray(result.data)
                ? result.data
                : [];

        console.log("Under Account Data:", data);

        const dropdown = $("underAccountId");

        dropdown.innerHTML =
            `<option value="0">Select</option>`;

        if (!data.length) {

            console.warn(
                "No Under Account records returned for Location:",
                locationId
            );

            return;
        }

        data.forEach(x => {

            const userId =
                x.userId ??
                x.UserId ??
                x.loginId ??
                x.LoginId;

            const userName =
                x.userName ??
                x.UserName ??
                "";

            const userTypeName =
                x.userTypeName ??
                x.UserTypeName ??
                "";

            if (userId) {

                const option =
                    document.createElement("option");

                option.value = userId;

                option.textContent =
                    `${userName} (${userTypeName})`;

                dropdown.appendChild(option);
            }
        });

    } catch (e) {

        console.error(
            "Under Account Error:",
            e
        );

        showMessage(
            e.message,
            false
        );
    }
}

// =====================================================
// LOAD USERS
// =====================================================

async function loadUsers() {

    const locationId = getLocationId();

    if (!locationId || locationId <= 0) {

        $("userTableBody").innerHTML =
            `<tr>
                <td colspan="9" class="empty">
                    Please select a Location.
                </td>
            </tr>`;

        return;
    }

    try {

        // const response = await fetch(
        //     `${apiBase}/list?locationId=${encodeURIComponent(locationId)}`
        // );

        const response = await fetch(
            `${apiBase}/list?locationId=${encodeURIComponent(locationId)}`,
            {
                headers: currentHeaders(),
                cache: "no-store"
            }
        );

        if (!response.ok) {
            throw new Error("Unable to load users.");
        }

        const data = await response.json();

        const body = $("userTableBody");

        if (!data.length) {

            body.innerHTML =
                `<tr>
                    <td colspan="9" class="empty">
                        No users found.
                    </td>
                </tr>`;

            return;
        }

        body.innerHTML = data.map(x => `
            <tr>
                <td>${x.userId}</td>
                <td>${escapeHtml(x.userName)}</td>
                <td>${escapeHtml(x.jobRole)}</td>
                <td>${escapeHtml(x.mobile)}</td>
                <td>${escapeHtml(x.email)}</td>
                <td>${escapeHtml(x.userTypeName)}</td>
                <td>${escapeHtml(x.underAccount)}</td>
                <td>${escapeHtml(x.location)}</td>
                <td>
                    <button
                        class="btn secondary"
                        onclick="editUser(${x.userId})">
                        Edit
                    </button>

                    <button
                        class="btn danger"
                        onclick="deleteUser(${x.userId})">
                        Delete
                    </button>
                </td>
            </tr>
        `).join("");

    } catch (e) {

        showMessage(e.message, false);
    }
}


// =====================================================
// EDIT USER
// =====================================================

// async function editUser(id) {

//     try {

//         const response = await fetch(
//             `${apiBase}/${id}`,
//             {
//                 headers: currentHeaders()
//             }
//         );

//         if (!response.ok) {

//             const error =
//                 await response.json().catch(() => ({}));

//             throw new Error(
//                 error.message || "Unable to load user."
//             );
//         }

//         const x = await response.json();

//         $("userId").value = x.userId || "";
//         $("userName").value = x.userName || "";
//         $("password").value = "";

//         $("firstName").value = x.firstName || "";
//         $("middleName").value = x.middleName || "";
//         $("lastName").value = x.lastName || "";

//         $("email").value = x.email || "";
//         $("mobile").value = x.mobile || "";
//         $("phone").value = x.phone || "";

//         $("dob").value = toDateInput(x.dob);

//         $("gender").value = x.gender || "";
//         $("department").value = x.department || "";
//         $("jobRole").value = x.jobRole || "";

//         $("joinDate").value =
//             toDateInput(x.joinDate);

//         $("userTypeId").value =
//             x.userTypeId || 0;

//         $("userTypeName").value =
//             x.userTypeName || "";

//         $("address").value =
//             x.address || "";

//         $("securityQuestion").value =
//             x.securityQuestion || "";

//         $("securityAnswer").value =
//             x.securityAnswer || "";

//         $("note").value =
//             x.note || "";

//         // IMPORTANT
//         // Use user's actual location
//         if (x.locationId && Number(x.locationId) > 0) {

//             $("locationId").value =
//                 String(x.locationId);

//         } else {

//             const currentLocation =
//                 getLocationId();

//             if (currentLocation > 0) {
//                 $("locationId").value =
//                     String(currentLocation);
//             }
//         }

//         await loadUnderAccounts();

//         $("underAccountId").value =
//             x.underAccountId || 0;

//         $("btnSave").textContent =
//             "Update User";

//         $("passwordHint").textContent =
//             "(leave blank to keep current password)";

//         window.scrollTo({
//             top: 0,
//             behavior: "smooth"
//         });

//     } catch (e) {

//         showMessage(e.message, false);
//     }
// }

async function editUser(id) {
    try {
        const response = await fetch(`${apiBase}/${id}`, {
            headers: currentHeaders()
        });

        if (!response.ok) {
            const error = await response.json().catch(() => ({}));
            throw new Error(error.message || "Unable to load user.");
        }

        const x = await response.json();

        // Backend ID - hidden only
        $("userId").value = x.userId || "";

        // User credentials
        $("userName").value = x.userName || "";
        $("password").value = "";

        $("userName").readOnly = true;
        $("password").disabled = true;
        $("passwordHint").textContent = "(not editable during update)";

        // Disable Username and Password during Edit
        $("userName").readOnly = true;
        $("password").disabled = true;

        $("passwordHint").textContent = "(not editable during update)";

        // Other details
        $("firstName").value = x.firstName || "";
        $("middleName").value = x.middleName || "";
        $("lastName").value = x.lastName || "";
        $("email").value = x.email || "";
        $("mobile").value = x.mobile || "";
        $("phone").value = x.phone || "";

        $("dob").value = toDateInput(x.dob);
        $("gender").value = x.gender || "";
        $("department").value = x.department || "";
        $("jobRole").value = x.jobRole || "";
        $("joinDate").value = toDateInput(x.joinDate);

        $("userTypeId").value = x.userTypeId || 0;

        $("insuranceCompanyId").value =
            x.insuranceCompanyId || "";

        toggleInsuranceCompany();

        $("userTypeName").value = x.userTypeName || "";

        $("address").value = x.address || "";
        $("securityQuestion").value = x.securityQuestion || "";
        $("securityAnswer").value = x.securityAnswer || "";
        $("note").value = x.note || "";

        // Location
        // $("locationId").value =
        //     x.locationId || $("locationId").value;

        if (x.locationId && Number(x.locationId) > 0) {

            const editLocationId = String(x.locationId);

            console.log("Setting Edit Location:", editLocationId);

            const locationDropdown = $("locationId");

            const locationExists = Array.from(locationDropdown.options)
                .some(option => option.value === editLocationId);

            console.log("Location exists in dropdown:", locationExists);

            if (locationExists) {

                locationDropdown.value = editLocationId;

            } else {

                console.warn(
                    "Location ID not found in dropdown:",
                    editLocationId
                );

                await loadLocations();

                locationDropdown.value = editLocationId;
            }

            console.log(
                "Final Edit Location:",
                locationDropdown.value
            );

        } else {

            console.warn(
                "No valid LocationId returned from API:",
                x.locationId
            );
        }


        // Load Under Account according to selected location
        await loadUnderAccounts();

        $("underAccountId").value =
            x.underAccountId || 0;

        // Update mode
        $("btnSave").textContent = "Update User";

        window.scrollTo({
            top: 0,
            behavior: "smooth"
        });

    } catch (e) {
        showMessage(e.message, false);
    }
}

// =====================================================
// SAVE / UPDATE USER
// =====================================================

async function saveUser() {

    const id = $("userId").value;

    const locationId = getLocationId();

    // IMPORTANT
    // Never allow LocationID = 0
    if (!locationId || locationId <= 0) {

        showMessage(
            "Please select a valid Location before saving the user.",
            false
        );

        return;
    }

    // Validate Mobile and Phone before calling the API.
    const mobile = $("mobile").value.trim();
    const phone = $("phone").value.trim();
    const email = $("email").value.trim();

    if (mobile && !/^\d{10}$/.test(mobile)) {
        showMessage("Mobile must contain exactly 10 digits.", false);
        $("mobile").focus();
        return;
    }

    if (phone && !/^\d{10}$/.test(phone)) {
        showMessage("Phone must contain exactly 10 digits.", false);
        $("phone").focus();
        return;
    }

    // Email is optional, but if entered it must be in a valid format.
    if (email && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) {
        showMessage("Please enter a valid email address.", false);
        $("email").focus();
        return;
    }

    const payload = {

        userId: id
            ? Number(id)
            : null,

        userName:
            $("userName").value.trim(),

        password:
            $("password").value,

        firstName:
            $("firstName").value.trim(),

        middleName:
            $("middleName").value.trim(),

        lastName:
            $("lastName").value.trim(),

        address:
            $("address").value.trim(),

        phone:
            $("phone").value.trim(),

        mobile:
            $("mobile").value.trim(),

        email:
            $("email").value.trim(),

        dob:
            toApiDate($("dob").value),

        gender:
            $("gender").value,

        department:
            $("department").value.trim(),

        jobRole:
            $("jobRole").value.trim(),

        joinDate:
            toApiDate($("joinDate").value),

        note:
            $("note").value.trim(),

        securityQuestion:
            $("securityQuestion").value.trim(),

        securityAnswer:
            $("securityAnswer").value.trim(),

        userTypeId:
            Number($("userTypeId").value || 0),


        insuranceCompanyId:
            Number($("insuranceCompanyId").value) || null,

        userTypeName:
            $("userTypeName").value.trim(),

        underAccountId:
            Number($("underAccountId").value || 0),

        // IMPORTANT
        locationId:
            locationId
    };

    console.log(
        "User Save Payload:",
        payload
    );


    if (!payload.userName) {

        showMessage(
            "Username is required.",
            false
        );

        return;
    }


    try {

        const response = await fetch(
            id
                ? `${apiBase}/${id}`
                : apiBase,
            {
                method: id
                    ? "PUT"
                    : "POST",

                headers: {
                    "Content-Type":
                        "application/json",

                    ...currentHeaders()
                },

                body:
                    JSON.stringify(payload)
            }
        );

        const result =
            await response
                .json()
                .catch(() => ({}));


        if (!response.ok) {

            throw new Error(
                result.message ||
                "Unable to save user."
            );
        }


        showMessage(
            result.message ||
            "Saved successfully.",
            true
        );


        clearForm();

        await loadUnderAccounts();

        await loadUsers();

    } catch (e) {

        showMessage(
            e.message,
            false
        );
    }
}


// =====================================================
// DELETE USER
// =====================================================

async function deleteUser(id) {

    if (!confirm(
        "Are you sure you want to delete this user?"
    )) {
        return;
    }

    try {

        const response =
            await fetch(
                `${apiBase}/${id}`,
                {
                    method: "DELETE",
                    headers: currentHeaders()
                }
            );


        const result =
            await response
                .json()
                .catch(() => ({}));


        if (!response.ok) {

            throw new Error(
                result.message ||
                "Unable to delete user."
            );
        }


        showMessage(
            result.message ||
            "User deleted successfully.",
            true
        );


        await loadUsers();

    } catch (e) {

        showMessage(
            e.message,
            false
        );
    }
}


// =====================================================
// CLEAR FORM
// =====================================================

// function clearForm() {

//     // Preserve current location before clearing
//     const currentLocation =
//         getLocationId();

//     document
//         .querySelectorAll(
//             "input, textarea"
//         )
//         .forEach(el => {

//             if (
//                 el.id !== "userTypeId"
//             ) {
//                 el.value = "";
//             }
//         });


//     $("userTypeId").value = 0;

//     $("gender").value = "";

//     $("underAccountId").value = 0;


//     // Restore location
//     if (
//         currentLocation &&
//         currentLocation > 0
//     ) {

//         $("locationId").value =
//             String(currentLocation);

//     } else {

//         const savedLocation =
//             sessionStorage.getItem(
//                 "LocationID"
//             ) ||
//             sessionStorage.getItem(
//                 "TempLocation"
//             );

//         if (
//             savedLocation &&
//             Number(savedLocation) > 0
//         ) {

//             $("locationId").value =
//                 String(savedLocation);
//         }
//     }


//     $("btnSave").textContent =
//         "Save User";

//     $("passwordHint").textContent =
//         "(required for new user)";

//     hideMessage();
// }


function clearForm() {

    document.querySelectorAll("input, textarea").forEach(el => {
        if (el.id !== "userTypeId") {
            el.value = "";
        }
    });

    $("userId").value = "";

    // Enable Username and Password for NEW user
    $("userName").readOnly = false;
    $("password").disabled = false;

    $("password").value = "";

    $("passwordHint").textContent =
        "(required for new user)";

    $("userTypeId").value = 0;
    $("insuranceCompanyId").value = "";
    toggleInsuranceCompany();
    $("userTypeName").value = "";

    $("gender").value = "";
    $("underAccountId").value = 0;

    const savedLocation =
        sessionStorage.getItem("LocationID") ||
        sessionStorage.getItem("TempLocation");

    if (savedLocation) {
        $("locationId").value = savedLocation;
    }

    $("btnSave").textContent = "Save User";

    hideMessage();
}
// =====================================================
// LOGIN HEADER
// =====================================================


function currentHeaders() {
    const loginId =
        sessionStorage.getItem("loginId") ||
        sessionStorage.getItem("OTPUserID");

    const token =
        sessionStorage.getItem("authToken") ||
        localStorage.getItem("authToken");

    const headers = {};

    if (loginId) {
        headers["X-Login-Id"] = loginId;
    }

    if (token) {
        headers["Authorization"] = `Bearer ${token}`;
    }

    return headers;
}

function currentHeadersOld() {

    const loginId =
        sessionStorage.getItem("loginId") ||
        sessionStorage.getItem("OTPUserID");

    return loginId
        ? {
            "X-Login-Id": loginId
        }
        : {};
}


// =====================================================
// DATE FUNCTIONS
// =====================================================

function toDateInput(value) {

    if (!value)
        return "";

    const parts =
        value.split("/");

    if (parts.length === 3) {

        return `${parts[2]}-${parts[1].padStart(2, "0")}-${parts[0].padStart(2, "0")}`;
    }

    return value.substring(0, 10);
}


function toApiDate(value) {

    if (!value)
        return "";

    const parts =
        value.split("-");

    return parts.length === 3
        ? `${parts[2]}/${parts[1]}/${parts[0]}`
        : value;
}


// =====================================================
// MESSAGE
// =====================================================

function showMessage(
    message,
    success
) {

    const el =
        $("message");

    el.textContent =
        message;

    el.className =
        `message ${success
            ? "success"
            : "error"
        }`;
}


function hideMessage() {

    $("message").className =
        "message hidden";
}


// =====================================================
// HTML ENCODING
// =====================================================

function escapeHtml(value) {

    return String(
        value ?? ""
    )
        .replaceAll(
            "&",
            "&amp;"
        )
        .replaceAll(
            "<",
            "&lt;"
        )
        .replaceAll(
            ">",
            "&gt;"
        )
        .replaceAll(
            '"',
            "&quot;"
        )
        .replaceAll(
            "'",
            "&#039;"
        );
}