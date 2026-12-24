// "Browse & Upload Document" section for the Send Mail popup (same look and behaviour as SAT).
// Used by the CAR, CPM, MBD, Boiler and Office Package / Household Generate Slip pages.
(function () {
    'use strict';

    window.createMailUpload = function () {
        let uploadedDocuments = [];
        const attachmentList = document.querySelector('#mailPopup .mail-attachment-list');

        const style = document.createElement('style');
        style.textContent = `
            .mail-upload-documents{grid-column:2;width:100%;box-sizing:border-box;margin-top:12px;padding:12px;border:1px dashed #b8c8df;border-radius:10px;background:#f8fbff}
            .mail-upload-documents-actions{display:flex;justify-content:center;align-items:center}
            .mail-upload-browse-button{border:1px solid #0b4ca3;border-radius:7px;background:#fff;color:#0b4ca3;padding:9px 16px;font:inherit;font-weight:600;cursor:pointer}
            .mail-upload-browse-button:hover{background:#edf5ff}
            .mail-uploaded-document-list{display:flex;flex-direction:column;gap:7px}
            .mail-uploaded-document-list:not(:empty){margin-top:9px}
            .mail-uploaded-document-row{display:flex;align-items:center;justify-content:space-between;gap:10px;padding:8px 10px;background:#fff;border:1px solid #e0e8f2;border-radius:7px;min-width:0}
            .mail-uploaded-document-name{overflow:hidden;text-overflow:ellipsis;white-space:nowrap;font-size:13px;color:#24364b}
            .mail-uploaded-document-remove{flex:0 0 auto;border:0;background:transparent;color:#c62828;font-size:19px;line-height:1;cursor:pointer;padding:2px 6px}
        `;
        document.head.appendChild(style);

        const section = document.createElement('div');
        section.className = 'mail-upload-documents';
        section.innerHTML = `
            <div class="mail-upload-documents-actions">
                <button type="button" class="mail-upload-browse-button">&#xFF0B; Browse &amp; Upload Document</button>
                <input type="file" multiple hidden accept=".pdf,.doc,.docx,.xls,.xlsx,.csv,.txt,.jpg,.jpeg,.png">
            </div>
            <div class="mail-uploaded-document-list" aria-live="polite"></div>`;
        attachmentList.insertAdjacentElement('afterend', section);

        const browse = section.querySelector('.mail-upload-browse-button');
        const picker = section.querySelector('input[type=file]');
        const list = section.querySelector('.mail-uploaded-document-list');
        const keyOf = file => `${file.name}:${file.size}:${file.lastModified}`;
        const clearError = () => {
            const error = document.getElementById('mailError');
            if (error) { error.textContent = ''; error.hidden = true; }
        };

        function render() {
            list.replaceChildren();
            uploadedDocuments.forEach((file, index) => {
                const row = document.createElement('div');
                row.className = 'mail-uploaded-document-row';
                const name = document.createElement('span');
                name.className = 'mail-uploaded-document-name';
                name.textContent = `\u{1F4CE} ${file.name}`;
                name.title = file.name;
                const remove = document.createElement('button');
                remove.type = 'button';
                remove.className = 'mail-uploaded-document-remove';
                remove.setAttribute('aria-label', `Remove ${file.name}`);
                remove.title = 'Remove document';
                remove.textContent = '\u00D7';
                remove.addEventListener('click', () => { uploadedDocuments.splice(index, 1); render(); clearError(); });
                row.append(name, remove);
                list.appendChild(row);
            });
        }

        browse.addEventListener('click', () => picker.click());
        picker.addEventListener('change', () => {
            const existing = new Set(uploadedDocuments.map(keyOf));
            Array.from(picker.files || []).forEach(file => {
                if (!existing.has(keyOf(file))) { uploadedDocuments.push(file); existing.add(keyOf(file)); }
            });
            picker.value = '';
            render();
            clearError();
        });

        const clear = () => { uploadedDocuments = []; render(); };
        // Start with an empty list every time the popup is opened (same as SAT).
        document.getElementById('mailBtn')?.addEventListener('click', clear);

        return {
            // Attachment entries in the shape the send code expects.
            files: () => uploadedDocuments.map(file => ({ name: file.name, contentType: file.type || 'application/octet-stream', blob: file })),
            clear
        };
    };
})();
