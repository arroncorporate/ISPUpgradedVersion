// =====================================================
// Common.js - shared helpers used across master pages
// (User Master, Entity Migration, and future master pages)
// =====================================================

const API_ROOT = "/api/master";

// ---------------------------------------------------------------
// DOM SHORTHAND
// ---------------------------------------------------------------
function $(id) {
    return document.getElementById(id);
}
function byId(id) {
    return document.getElementById(id);
}

// ---------------------------------------------------------------
// AUTH / SESSION
// ---------------------------------------------------------------
function currentHeaders() {
    const loginId = sessionStorage.getItem("loginId") || sessionStorage.getItem("OTPUserID");
    return loginId ? { "X-Login-Id": loginId } : {};
}

// Reads the logged-in user's display name.
// MATCH YOUR APP: update the key names below once you confirm what dashboard.js
// actually stores in sessionStorage (check via browser devtools: sessionStorage).
function currentUserName() {
    return sessionStorage.getItem("userName")
        || sessionStorage.getItem("loginName")
        || sessionStorage.getItem("welcomeUser")
        || "";
}

// ---------------------------------------------------------------
// LISTED ENTITY DROPDOWN
// Shared because more than one master page may need to populate
// a "Listed Entity" select the same way.
// ---------------------------------------------------------------
async function loadListedEntities(selectId = "listedEntity") {
    const dd = $(selectId);
    if (!dd) return [];

    try {
        const response = await fetch(`${API_ROOT}/entity/listed-entities`, { headers: currentHeaders() });
        if (!response.ok) throw new Error("Unable to load listed entities.");

        const data = toArray(await response.json());
        dd.innerHTML = `<option value="">-- Select Listed Entity --</option>`;

        data.forEach(x => {
            const opt = document.createElement("option");
            opt.value = x.id ?? x.ID ?? x.Id;
            opt.textContent = x.listedEntity ?? x.ListedEntity ?? "";
            dd.appendChild(opt);
        });

        return data;
    } catch (e) {
        showGlobalMessage(e.message, false);
        return [];
    }
}

// ---------------------------------------------------------------
// GENERAL RESPONSE / DATA HELPERS
// ---------------------------------------------------------------
function toArray(result) {
    return Array.isArray(result) ? result : Array.isArray(result?.data) ? result.data : [];
}

function escapeHtml(value) {
    return String(value ?? "")
        .replaceAll("&", "&amp;")
        .replaceAll("<", "&lt;")
        .replaceAll(">", "&gt;")
        .replaceAll('"', "&quot;")
        .replaceAll("'", "&#039;");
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
        showGlobalMessage(e.message, false);
    }
}

// ---------------------------------------------------------------
// SHARED MESSAGE BANNER
// Expects a page to have <div id="message" class="message hidden"></div>
// ---------------------------------------------------------------
function showGlobalMessage(message, success) {
    const el = $("message");
    if (!el) return;
    el.textContent = message;
    el.className = `message ${success ? "success" : "error"}`;
}

function hideGlobalMessage() {
    const el = $("message");
    if (el) el.className = "message hidden";
}

// ---------------------------------------------------------------
// SHARED NOTICE MODAL
// Expects the notice modal markup from EntityMigration.html / similar pages:
// #messageModal, #messageModalTitle, #messageModalBody, #btnMessageOk
// ---------------------------------------------------------------
function showNotice(title, body) {
    const modal = $("messageModal");
    if (!modal) { alert(`${title}: ${body}`); return; }

    $("messageModalTitle").textContent = title;
    $("messageModalBody").textContent = body;
    modal.classList.remove("hidden");
}

document.addEventListener("DOMContentLoaded", () => {
    const okBtn = $("btnMessageOk");
    if (okBtn) okBtn.addEventListener("click", () => $("messageModal").classList.add("hidden"));

    const yearSpan = $("year");
    if (yearSpan) yearSpan.textContent = new Date().getFullYear();
});
