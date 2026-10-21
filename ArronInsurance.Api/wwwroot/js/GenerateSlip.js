function toggle(id) {
    var section = document.getElementById(id);
    if (!section) return;

    var content = section.querySelector('.content');
    var arrow = section.querySelector('.section-arrow, .claim-section-arrow');
    if (!content || !arrow) return;

    var isHidden = window.getComputedStyle(content).display === 'none';

    if (isHidden) {
        content.style.display = 'block';
        section.classList.remove('collapsed');
        section.classList.add('expanded');
        arrow.innerHTML = '&#x2303;';
    } else {
        content.style.display = 'none';
        section.classList.remove('expanded');
        section.classList.add('collapsed');
        arrow.innerHTML = '&#x2304;';
    }
}

// function openMailPopup() {
//     var overlay = document.getElementById("mailOverlay");
//     var popup = document.getElementById("mailPopup");

//     if (overlay) overlay.style.display = "block";
//     if (popup) popup.style.display = "block";
// }

// function closeMailPopup() {
//     var overlay = document.getElementById("mailOverlay");
//     var popup = document.getElementById("mailPopup");

//     if (overlay) overlay.style.display = "none";
//     if (popup) popup.style.display = "none";
// }

function openMailPopup() {
    var overlay = document.getElementById("mailOverlay");
    var popup = document.getElementById("mailPopup");

    if (overlay) {
        overlay.hidden = false;
        overlay.style.display = "block";
    }

    if (popup) {
        popup.hidden = false;
        popup.style.display = "block";
    }

    // Focus To field
    setTimeout(function () {
        var mailTo = document.getElementById("mailTo");

        if (mailTo) {
            mailTo.focus();
        }
    }, 100);
}

function closeMailPopup() {
    var overlay = document.getElementById("mailOverlay");
    var popup = document.getElementById("mailPopup");

    if (overlay) {
        overlay.hidden = true;
        overlay.style.display = "none";
    }

    if (popup) {
        popup.hidden = true;
        popup.style.display = "none";
    }

    // Close autocomplete suggestions
    var toSuggestions =
        document.getElementById("mailToSuggestions");

    var ccSuggestions =
        document.getElementById("mailCcSuggestions");

    if (toSuggestions) {
        toSuggestions.hidden = true;
    }

    if (ccSuggestions) {
        ccSuggestions.hidden = true;
    }
}


// ============================================================
// CGL-style email recipient autocomplete for IAR
// ============================================================
(function () {
    'use strict';
    const states = new Map();
    const cache = new Map();
    const $ = id => document.getElementById(id);

    function showSuggestions(input, list) {
        list.hidden = false;
        input.setAttribute('aria-expanded', 'true');
    }

    function hideSuggestions(input) {
        const list = $(`${input.id}Suggestions`);
        if (list) list.hidden = true;
        input.setAttribute('aria-expanded', 'false');
    }

    function addSuggestion(input, title, detail, action) {
        const list = $(`${input.id}Suggestions`);
        if (!list) return;
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'mail-suggestion';
        button.setAttribute('role', 'option');
        const strong = document.createElement('strong');
        strong.textContent = title;
        button.appendChild(strong);
        if (detail) {
            const small = document.createElement('small');
            small.textContent = detail;
            button.appendChild(small);
        }
        button.addEventListener('click', action);
        list.appendChild(button);
        showSuggestions(input, list);
    }

    function addMessage(input, message) {
        const list = $(`${input.id}Suggestions`);
        if (!list) return;
        list.replaceChildren();
        const div = document.createElement('div');
        div.className = 'mail-suggestion';
        div.textContent = message;
        list.appendChild(div);
        showSuggestions(input, list);
    }

    function addRecipients(input, addresses) {
        const value = input.value;
        const separator = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
        const previous = separator < 0 ? [] : value.slice(0, separator).split(/[;,]/).map(x => x.trim()).filter(Boolean);
        const all = new Map();
        [...previous, ...addresses].forEach(address => {
            const v = (address || '').trim();
            if (v) all.set(v.toLowerCase(), v);
        });
        input.value = all.size ? [...all.values()].join('; ') + '; ' : '';
        hideSuggestions(input);
        input.focus();
    }

    function render(input, recipients, term) {
        const list = $(`${input.id}Suggestions`);
        if (!list) return;
        list.replaceChildren();
        const normalized = (recipients || []).map(x => ({
            emailAddress: x.emailAddress ?? x.EmailAddress ?? '',
            groupName: x.groupName ?? x.GroupName ?? '',
            displayName: x.displayName ?? x.DisplayName ?? ''
        })).filter(x => x.emailAddress);
        const groups = new Map();
        normalized.forEach(x => {
            const key = x.groupName.trim().toLowerCase();
            if (!key || !key.includes(term.toLowerCase())) return;
            if (!groups.has(key)) groups.set(key, { name: x.groupName.trim(), addresses: new Map() });
            groups.get(key).addresses.set(x.emailAddress.toLowerCase(), x.emailAddress);
        });
        groups.forEach(group => addSuggestion(input, `Group: ${group.name}`, `${group.addresses.size} email recipient(s)`, () => addRecipients(input, [...group.addresses.values()])));

        const unique = new Map();
        normalized.forEach(x => { if (!unique.has(x.emailAddress.toLowerCase())) unique.set(x.emailAddress.toLowerCase(), x); });
        unique.forEach(x => addSuggestion(input, x.displayName ? `${x.displayName} <${x.emailAddress}>` : x.emailAddress, x.groupName, () => addRecipients(input, [x.emailAddress])));
        if (!list.childElementCount) addMessage(input, 'No matching email recipients found.');
        else showSuggestions(input, list);
    }

    async function search(event) {
        const input = event.currentTarget;
        const list = $(`${input.id}Suggestions`);
        const state = states.get(input.id) || {};
        clearTimeout(state.timer);
        if (state.controller) state.controller.abort();
        const term = input.value.split(/[;,]/).pop().trim();
        list.replaceChildren();
        hideSuggestions(input);
        if (term.length < 2) return;
        const key = term.toLowerCase();
        if (cache.has(key)) { render(input, cache.get(key), term); return; }
        state.timer = setTimeout(async () => {
            state.controller = new AbortController();
            try {
                const response = await fetch(`/GenerateSlip/email-recipients?searchTerm=${encodeURIComponent(term)}`, { signal: state.controller.signal });
                if (!response.ok) throw new Error('Recipient search failed.');
                const data = await response.json();
                if (input.value.split(/[;,]/).pop().trim().toLowerCase() !== key) return;
                cache.set(key, data);
                if (cache.size > 50) cache.delete(cache.keys().next().value);
                render(input, data, term);
            } catch (e) {
                if (e.name !== 'AbortError') addMessage(input, 'Unable to search email recipients.');
            }
        }, 450);
        states.set(input.id, state);
    }

    document.addEventListener('DOMContentLoaded', function () {
        ['mailTo', 'mailCc'].forEach(id => { const el = $(id); if (el) el.addEventListener('input', search); });
        document.addEventListener('keydown', function (event) { if (event.key === 'Escape') closeMailPopup(); });
        const form = $('emailForm');
        if (form) form.addEventListener('submit', function () {
            const button = $('sendEmail');
            if (button) { button.disabled = true; button.textContent = 'Sending...'; }
        });
        const root = document.querySelector('.page[data-mail-sent]');
        if (root && root.getAttribute('data-mail-sent') === '1' && window.Swal) {
            Swal.fire({ icon: 'success', title: 'Mail Sent!', text: 'Quotation has been sent to ' + (root.getAttribute('data-mail-to') || ''), confirmButtonColor: '#0638bd' });
        }
    });
})();
