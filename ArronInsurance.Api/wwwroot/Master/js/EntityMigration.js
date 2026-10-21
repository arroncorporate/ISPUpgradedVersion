// =====================================================
// Entity Migration - all client-side logic
// =====================================================
const apiBase = "/api/master/entity";
const PAGE_SIZE = 10;

const $ = id => document.getElementById(id);

let allEntities = [];
let currentPage = 1;
let previewRecords = [];

document.addEventListener("DOMContentLoaded", async () => {
    bindEvents();
    toggleMigrationDate();
    $("uploadedBy").value = currentUserName();   // always the logged-in user, not editable
    await loadListedEntities();
    await loadEntities();
});
function currentUserName() {
    return sessionStorage.getItem("UserID")
        || sessionStorage.getItem("loginName")
        || sessionStorage.getItem("welcomeUser")
        || "";
}
function clearForm() {
    $("entityId").value = 0;
    $("listedEntity").value = "";
    ["coCode", "entityName", "vertical", "migrationDate", "servers", "relationship"]
        .forEach(id => $(id).value = "");
    $("migrationStatus").value = "";
    $("listedStatus").value = "";

    toggleMigrationDate();
    $("btnSave").textContent = "Save";
    hideMessage();
}

function bindEvents() {
    $("btnSave").addEventListener("click", saveEntity);
    $("btnReset").addEventListener("click", clearForm);
    $("btnAddNew").addEventListener("click", clearForm);
    $("btnNew").addEventListener("click", clearForm);

    $("migrationStatus").addEventListener("change", toggleMigrationDate);

    // Entity name: letters and spaces only
    $("entityName").addEventListener("keypress", e => {
        if (!/[a-zA-Z\s]/.test(e.key)) e.preventDefault();
    });

    $("fuExcelFile").addEventListener("change", e => validateUpload(e.target));
    $("btnUploadValidate").addEventListener("click", uploadAndValidate);
    $("btnDownloadTemplate").addEventListener("click", () => downloadFile(`${apiBase}/template`, "EntityMigrationTemplate.xlsx"));

    $("btnExportExcel").addEventListener("click", exportExcel);
    $("btnApplyFilter").addEventListener("click", () => { currentPage = 1; loadEntities(); });
    $("btnClearFilter").addEventListener("click", () => {
        $("filterCoCode").value = "";
        $("filterName").value = "";
        currentPage = 1;
        loadEntities();
    });

    $("btnPopupCancel").addEventListener("click", closePreview);
    $("btnPopupSave").addEventListener("click", saveAllPreview);
    $("btnMessageOk").addEventListener("click", () => $("messageModal").classList.add("hidden"));
}

// =====================================================
// MIGRATION DATE TOGGLE
// =====================================================
function toggleMigrationDate() {
    const wrapper = $("migrationDateWrap");
    const date = $("migrationDate");

    if ($("migrationStatus").value === "Migrated") {
        wrapper.style.display = "";
        date.required = true;
    } else {
        wrapper.style.display = "none";
        date.required = false;
        date.value = "";
    }
}

// =====================================================
// FILE VALIDATION
// =====================================================
function validateUpload(input) {
    const message = $("uploadMessage");

    if (!input.files.length) {
        message.innerHTML = "";
        return;
    }

    const fileName = input.files[0].name.toLowerCase();

    if (!fileName.endsWith(".xlsx")) {
        message.textContent = "Please select an .xlsx file.";
        message.className = "upload-message error";
        input.value = "";
        return;
    }

    message.textContent = "File selected: " + input.files[0].name;
    message.className = "upload-message success";
}

// =====================================================
// LISTED ENTITY DROPDOWN
// =====================================================
async function loadListedEntities(selectId = "listedEntity") {
    const dd = $(selectId);
    if (!dd) { console.log("loadListedEntities: dropdown element not found:", selectId); return []; }

    try {
        const response = await fetch("/api/master/entity/listed-entities", { headers: currentHeaders() });
        console.log("loadListedEntities: HTTP status", response.status);

        if (!response.ok) throw new Error("Unable to load listed entities.");

        const raw = await response.json();
        console.log("loadListedEntities: raw response", raw);

        const data = toArray(raw);
        console.log("loadListedEntities: parsed array", data);

        dd.innerHTML = `<option value="">-- Select Listed Entity --</option>`;

        data.forEach(x => {
            const opt = document.createElement("option");
            opt.value = x.id ?? x.ID ?? x.Id;
            opt.textContent = x.listedEntity ?? x.ListedEntity ?? "";
            dd.appendChild(opt);
        });

        return data;
    } catch (e) {
        console.log("loadListedEntities: error", e);
        showMessage(e.message, false);
        return [];
    }
}

// =====================================================
// LOAD / RENDER ENTITY LIST
// =====================================================
async function loadEntities() {
    const params = new URLSearchParams({
        coCode: $("filterCoCode").value.trim(),
        name: $("filterName").value.trim()
    });

    try {
        const response = await fetch(`${apiBase}/list?${params}`, { headers: currentHeaders() });
        if (!response.ok) throw new Error("Unable to load entities.");

        allEntities = toArray(await response.json());
        renderEntities();
    } catch (e) {
        $("entityTableBody").innerHTML = `<tr><td colspan="12" class="empty">${escapeHtml(e.message)}</td></tr>`;
    }
}

function renderEntities() {
    const body = $("entityTableBody");

    if (!allEntities.length) {
        body.innerHTML = `<tr><td colspan="12" class="empty">No data available</td></tr>`;
        $("pager").innerHTML = "";
        return;
    }

    const totalPages = Math.ceil(allEntities.length / PAGE_SIZE);
    if (currentPage > totalPages) currentPage = totalPages;

    const rows = allEntities.slice((currentPage - 1) * PAGE_SIZE, currentPage * PAGE_SIZE);

    body.innerHTML = rows.map(x => `
        <tr>
            <td>${escapeHtml(x.coCode)}</td>
            <td class="entity-name-cell" title="${escapeHtml(x.entityName)}">${escapeHtml(x.entityName)}</td>
            <td>${escapeHtml(x.abexMigrationStatus)}</td>
            <td>${formatDate(x.migrationDate, false)}</td>
            <td>${escapeHtml(x.vertical)}</td>
            <td>${escapeHtml(x.servers)}</td>
            <td>${escapeHtml(x.listedEntity)}</td>
            <td>${escapeHtml(x.listedStatus)}</td>
            <td>${escapeHtml(x.relationship)}</td>
            <td>${escapeHtml(x.uploadedBy)}</td>
            <td>${formatDate(x.uploadedOn, true)}</td>
            <td>
                <div class="action-links">
                    <button class="btn secondary small" onclick="editEntity(${Number(x.id)})">Edit</button>
                    <button class="btn danger small" onclick="deleteEntity(${Number(x.id)})">Delete</button>
                </div>
            </td>
        </tr>
    `).join("");

    renderPager(totalPages);
}

function renderPager(totalPages) {
    const pager = $("pager");
    if (totalPages <= 1) { pager.innerHTML = ""; return; }

    let html = "";
    for (let i = 1; i <= totalPages; i++) {
        html += `<button class="${i === currentPage ? "active" : ""}" onclick="goToPage(${i})">${i}</button>`;
    }
    pager.innerHTML = html;
}

function goToPage(page) {
    currentPage = page;
    renderEntities();
}

// =====================================================
// EDIT
// =====================================================
async function editEntity(id) {
    try {
        const response = await fetch(`${apiBase}/${id}`, { headers: currentHeaders() });
        if (!response.ok) {
            const error = await response.json().catch(() => ({}));
            throw new Error(error.message || "Unable to load entity.");
        }

        const x = await response.json();

        $("entityId").value = x.id || 0;
        $("listedEntity").value = x.listedEntityId ? String(x.listedEntityId) : "";
        $("coCode").value = x.coCode || "";
        $("entityName").value = x.entityName || "";
        $("vertical").value = x.vertical || "";
        $("migrationStatus").value = x.abexMigrationStatus || "";
        toggleMigrationDate();
        $("migrationDate").value = toDateInput(x.migrationDate);
        $("servers").value = x.servers || "";
        $("listedStatus").value = x.listedStatus || "";
        $("relationship").value = x.relationship || "";
        $("uploadedBy").value = x.uploadedBy || "";

        $("btnSave").textContent = "Update";
        window.scrollTo({ top: 0, behavior: "smooth" });
    } catch (e) {
        showMessage(e.message, false);
    }
}

// =====================================================
// SAVE / UPDATE
// =====================================================
async function saveEntity() {
    const id = Number($("entityId").value || 0);

    const payload = {
        id: id,
        listedEntityId: $("listedEntity").value,
        coCode: $("coCode").value.trim(),
        entityName: $("entityName").value.trim(),
        vertical: $("vertical").value.trim(),
        abexMigrationStatus: $("migrationStatus").value,
        migrationDate: $("migrationDate").value,
        servers: $("servers").value.trim(),
        listedStatus: $("listedStatus").value,
        relationship: $("relationship").value.trim(),
        uploadedBy: $("uploadedBy").value.trim()
    };

    const error = validatePayload(payload);
    if (error) {
        showMessage(error, false);
        return;
    }

    try {
        const response = await fetch(id ? `${apiBase}/${id}` : apiBase, {
            method: id ? "PUT" : "POST",
            headers: { "Content-Type": "application/json", ...currentHeaders() },
            body: JSON.stringify(payload)
        });

        const result = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error(result.message || "Unable to save entity.");

        showNotice("Success", result.message || "Entity saved successfully.");
        clearForm();
        await loadEntities();
    } catch (e) {
        showMessage(e.message, false);
    }
}

function validatePayload(p) {
    if (!p.listedEntityId) return "Listed Entity is required.";
    if (!p.coCode) return "Co. Code is required.";
    if (!p.entityName) return "Name of Entity is required.";
    if (!/^[a-zA-Z\s]+$/.test(p.entityName)) return "Name of Entity must contain letters only.";
    if (!p.vertical) return "Vertical is required.";
    if (!p.abexMigrationStatus) return "ABEX Migration Status is required.";
    if (p.abexMigrationStatus === "Migrated" && !p.migrationDate) return "Migration Date is required.";
    if (!p.servers) return "Servers is required.";
    if (!p.listedStatus) return "Listed / Not listed is required.";
    if (!p.relationship) return "Relationship is required.";
    return "";
}

// =====================================================
// DELETE
// =====================================================
function confirmDelete() {
    return confirm("Are you sure you want to delete this entity record?");
}

async function deleteEntity(id) {
    if (!confirmDelete()) return;

    try {
        const response = await fetch(`${apiBase}/${id}`, {
            method: "DELETE",
            headers: currentHeaders()
        });

        const result = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error(result.message || "Unable to delete entity.");

        showMessage(result.message || "Entity deleted successfully.", true);
        await loadEntities();
    } catch (e) {
        showMessage(e.message, false);
    }
}

// =====================================================
// BULK UPLOAD + PREVIEW
// =====================================================
async function uploadAndValidate() {
    const input = $("fuExcelFile");
    const message = $("uploadMessage");

    if (!input.files.length) {
        message.textContent = "Please select a file to upload.";
        message.className = "upload-message error";
        return;
    }

    const formData = new FormData();
    formData.append("file", input.files[0]);

    try {
        const response = await fetch(`${apiBase}/upload-validate`, {
            method: "POST",
            headers: currentHeaders(),   // do not set Content-Type for FormData
            body: formData
        });

        const result = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error(result.message || "Unable to validate file.");

        previewRecords = toArray(result);
        openPreview();
    } catch (e) {
        message.textContent = e.message;
        message.className = "upload-message error";
    }
}

function openPreview() {
    const counts = { New: 0, Duplicate: 0, Missing: 0 };

    $("previewBody").innerHTML = previewRecords.length
        ? previewRecords.map(x => {
            const status = String(x.status ?? "");
            const key = getStatusKey(status);
            if (key) counts[key]++;

            return `
                <tr>
                    <td>${escapeHtml(x.coCode)}</td>
                    <td class="entity-name-cell" title="${escapeHtml(x.entityName)}">${escapeHtml(x.entityName)}</td>
                    <td>${escapeHtml(x.abexMigrationStatus)}</td>
                    <td>${escapeHtml(x.migrationDate) || "-"}</td>
                    <td>${escapeHtml(x.vertical)}</td>
                    <td>${escapeHtml(x.servers)}</td>
                    <td>${escapeHtml(x.listedEntity)}</td>
                    <td>${escapeHtml(x.listedStatus)}</td>
                    <td>${escapeHtml(x.relationship)}</td>
                    <td><span class="${getStatusCss(status)}">${escapeHtml(status)}</span></td>
                </tr>`;
        }).join("")
        : `<tr><td colspan="10" class="empty">No records found in file.</td></tr>`;

    $("previewSummary").textContent =
        `Total: ${previewRecords.length} | New: ${counts.New} | Duplicate: ${counts.Duplicate} | Missing data: ${counts.Missing}`;

    $("btnPopupSave").disabled = counts.New === 0;
    $("previewModal").classList.remove("hidden");
}

function closePreview() {
    $("previewModal").classList.add("hidden");
    previewRecords = [];
}

async function saveAllPreview() {
    const valid = previewRecords.filter(x => getStatusKey(String(x.status ?? "")) === "New");

    if (!valid.length) {
        showNotice("Notice", "There are no new valid records to save.");
        return;
    }

    try {
        const response = await fetch(`${apiBase}/bulk-save`, {
            method: "POST",
            headers: { "Content-Type": "application/json", ...currentHeaders() },
            body: JSON.stringify(valid)
        });

        const result = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error(result.message || "Unable to save records.");

        closePreview();
        $("fuExcelFile").value = "";
        $("uploadMessage").textContent = "";

        const extra = result.skippedRows?.length ? "\n\n" + result.skippedRows.join("\n") : "";
        showNotice("Success", (result.message || `${valid.length} record(s) saved successfully.`) + extra);
        await loadEntities();
    } catch (e) {
        showNotice("Error", e.message);
    }
}

function getStatusKey(status) {
    const s = status.toLowerCase();
    if (s.startsWith("new")) return "New";
    if (s.startsWith("dup")) return "Duplicate";
    if (s.startsWith("miss")) return "Missing";
    return "";
}

function getStatusCss(status) {
    switch (getStatusKey(status)) {
        case "New": return "status-new";
        case "Duplicate": return "status-dup";
        case "Missing": return "status-missing";
        default: return "";
    }
}

// =====================================================
// EXPORT / DOWNLOAD
// =====================================================
function exportExcel() {
    const params = new URLSearchParams({
        coCode: $("filterCoCode").value.trim(),
        name: $("filterName").value.trim()
    });
    downloadFile(`${apiBase}/export?${params}`, "EntityList.xlsx");
}

async function downloadFile(url, fileName) {
    try {
        const response = await fetch(url, { headers: currentHeaders() });
        if (!response.ok) throw new Error("Unable to download file.");

        const blob = await response.blob();
        const link = document.createElement("a");
        link.href = URL.createObjectURL(blob);
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        link.remove();
        URL.revokeObjectURL(link.href);
    } catch (e) {
        showMessage(e.message, false);
    }
}

// =====================================================
// CLEAR FORM
// =====================================================
function clearForm() {
    $("entityId").value = 0;
    $("listedEntity").value = "";
    ["coCode", "entityName", "vertical", "migrationDate", "servers", "relationship", "uploadedBy"]
        .forEach(id => $(id).value = "");
    $("migrationStatus").value = "";
    $("listedStatus").value = "";

    toggleMigrationDate();
    $("btnSave").textContent = "Save";
    hideMessage();
}

// =====================================================
// HELPERS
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


async function handleUnauthorized(response) {
    if (response.status === 401) {
        sessionStorage.removeItem("authToken");
        localStorage.removeItem("authToken");
        window.location.replace("/AdminLogin.html");
        throw new Error("Session expired. Please log in again.");
    }
}

function currentHeadersOld() {
    const loginId = sessionStorage.getItem("loginId") || sessionStorage.getItem("OTPUserID");
    return loginId ? { "X-Login-Id": loginId } : {};
}

function toArray(result) {
    return Array.isArray(result) ? result : Array.isArray(result?.data) ? result.data : [];
}

function toDateInput(value) {
    if (!value) return "";
    const v = String(value);
    if (v.includes("/")) {                       // MM/dd/yyyy
        const [m, d, y] = v.substring(0, 10).split("/");
        return `${y}-${m.padStart(2, "0")}-${d.padStart(2, "0")}`;
    }
    return v.substring(0, 10);                   // yyyy-MM-dd...
}

function formatDate(value, withTime) {
    if (!value) return "";
    const d = new Date(value);
    if (isNaN(d)) return escapeHtml(value);
    const pad = n => String(n).padStart(2, "0");
    const date = `${pad(d.getMonth() + 1)}/${pad(d.getDate())}/${d.getFullYear()}`;
    return withTime ? `${date} ${pad(d.getHours())}:${pad(d.getMinutes())}` : date;
}

function showMessage(message, success) {
    const el = $("message");
    el.textContent = message;
    el.className = `message ${success ? "success" : "error"}`;
}

function hideMessage() {
    $("message").className = "message hidden";
}

function showNotice(title, body) {
    $("messageModalTitle").textContent = title;
    $("messageModalBody").textContent = body;
    $("messageModal").classList.remove("hidden");
}

function escapeHtml(value) {
    return String(value ?? "")
        .replaceAll("&", "&amp;")
        .replaceAll("<", "&lt;")
        .replaceAll(">", "&gt;")
        .replaceAll('"', "&quot;")
        .replaceAll("'", "&#039;");
}