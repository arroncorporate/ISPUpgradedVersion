(function () {
    'use strict';

    const api = window.SuretyBond;
    const $ = id => document.getElementById(id);
    const params = new URLSearchParams(location.search);
    const quoteId = Number(params.get('quoteId')) || 0;
    const requestedQuotationId = Number(params.get('quotationId')) || 0;
    let quote = null;
    let saving = false;
    let hasUnsavedChanges = false;

    document.addEventListener('DOMContentLoaded', initialize);

    async function initialize() {
        $('saveQuotation').addEventListener('click', () => void save('Draft'));
        $('generateSlip').addEventListener('click', () => void save('Ready'));
        $('cancelQuotation').addEventListener('click', () => void cancelQuotation());
        $('toggleNotes').addEventListener('click', toggleNotes);
        $('documentList').addEventListener('click', event => void handleDocumentAction(event));
        $('suretyForm').addEventListener('input', markQuoteChanged);
        $('suretyForm').addEventListener('change', markQuoteChanged);
        window.addEventListener('beforeunload', event => {
            if (!hasUnsavedChanges)
                return;
            event.preventDefault();
            event.returnValue = '';
        });
        if (!quoteId)
            return;

        api.setLoader(true, 'Loading quotation...');
        try {
            quote = await api.json(quoteApiUrl(quoteId, requestedQuotationId));
            if (requestedQuotationId && requestedQuotationId !== quote.quotationId)
                throw new Error('The quotation reference does not match this Surety Bond quote.');
            updateQuotationUrl();
            populate(quote);
            renderDocuments(quote.documents || []);
            $('pageSubtitle').textContent = `Update quotation ${quote.quoteNumber}`;
            hasUnsavedChanges = false;
            updateActionButtons();
        } catch (error) {
            api.showMessage($('pageMessage'), error.message, 'error');
            $('suretyForm').hidden = true;
        } finally {
            api.setLoader(false);
        }
    }

    function populate(item) {
        const values = {
            projectDetails: item.projectDetails,
            projectTenor: item.projectTenor,
            biddingCompany: item.biddingCompany,
            beneficiary: item.beneficiary,
            beneficiaryAddress: item.beneficiaryAddress,
            tenderId: item.tenderId,
            contractValue: item.contractValue,
            rfpLoaDetails: item.rfpLoaDetails,
            bondType: item.bondType,
            bondValue: item.bondValue,
            bondTenor: item.bondTenor,
            submissionDate: item.submissionDate,
            startDate: item.startDate,
            endDate: item.endDate,
            notes: item.notes
        };
        Object.entries(values).forEach(([id, value]) => {
            const element = $(id);
            element.value = id.toLowerCase().includes('date') && value
                ? String(value).slice(0, 10)
                : value ?? '';
        });
        $('pageTitle').textContent = `Surety Bond Insurance - ${item.quoteNumber}`;
    }

    async function save(status) {
        if (saving)
            return;
        if (status === 'Ready' && !validateReady())
            return;
        if (status === 'Ready' &&
            !await api.confirm('Generate Slip', 'Save this quotation and generate its slip?'))
            return;

        saving = true;
        updateActionButtons();
        api.setLoader(true, 'Saving quotation...');
        try {
            const payload = buildPayload(status);
            if (!quote) {
                quote = await api.json('/api/surety-bond/quotes', {
                    method: 'POST',
                    body: JSON.stringify(payload)
                });
                payload.quotationId = quote.quotationId;
            }
            if (quote) {
                payload.rowVersion = quote.rowVersion;
                quote = await api.json(quoteApiUrl(quote.quoteId, quote.quotationId), {
                    method: 'PUT',
                    body: JSON.stringify(payload)
                });
            }
            await uploadSelectedFiles();
            quote = await api.json(quoteApiUrl(quote.quoteId, quote.quotationId));
            updateQuotationUrl();
            hasUnsavedChanges = false;
            $('pageTitle').textContent = `Surety Bond Insurance - ${quote.quoteNumber}`;
            updateActionButtons();
            renderDocuments(quote.documents || []);
            api.showMessage(
                $('pageMessage'),
                `${quote.quoteNumber} saved as ${quote.status}.`,
                'success',
                status === 'Ready' ? 'Quotation Ready' : 'Quotation Saved',
                status !== 'Ready');
            $('pageMessage').hidden = true;

            if (status === 'Ready')
                location.href = `/SuretyBond/surety-bond-rfq-slip.html?quoteId=${quote.quoteId}&quotationId=${quote.quotationId}`;
        } catch (error) {
            api.showMessage($('pageMessage'), error.message, 'error');
        } finally {
            saving = false;
            updateActionButtons();
            api.setLoader(false);
        }
    }

    function buildPayload(status) {
        const number = id => {
            const value = $(id).value.trim();
            return value === '' ? null : Number(value);
        };
        const date = id => $(id).value || null;
        return {
            projectDetails: $('projectDetails').value.trim(),
            projectTenor: $('projectTenor').value.trim(),
            biddingCompany: $('biddingCompany').value.trim(),
            beneficiary: $('beneficiary').value.trim(),
            beneficiaryAddress: $('beneficiaryAddress').value.trim(),
            tenderId: $('tenderId').value.trim(),
            contractValue: number('contractValue'),
            rfpLoaDetails: $('rfpLoaDetails').value.trim(),
            bondType: $('bondType').value.trim(),
            bondValue: number('bondValue'),
            bondTenor: $('bondTenor').value.trim(),
            submissionDate: date('submissionDate'),
            startDate: date('startDate'),
            endDate: date('endDate'),
            notes: $('notes').value.trim(),
            status,
            quotationId: quote?.quotationId || null,
            rowVersion: quote?.rowVersion || null
        };
    }

    function quoteApiUrl(id, quotationId) {
        const query = quotationId ? `?quotationId=${encodeURIComponent(quotationId)}` : '';
        return `/api/surety-bond/quotes/${encodeURIComponent(id)}${query}`;
    }

    function updateQuotationUrl() {
        if (!quote)
            return;
        const url = new URL(location.href);
        url.searchParams.set('quoteId', String(quote.quoteId));
        url.searchParams.set('quotationId', String(quote.quotationId));
        history.replaceState(null, '', url);
    }

    function validateReady() {
        const required = [
            ['projectDetails', 'Project Details'],
            ['projectTenor', 'Project Tenor'],
            ['biddingCompany', 'Bidding Company'],
            ['beneficiary', 'Beneficiary'],
            ['beneficiaryAddress', 'Beneficiary Address'],
            ['tenderId', 'Tender ID'],
            ['contractValue', 'Contract Value'],
            ['rfpLoaDetails', 'RFP/LOA Details'],
            ['bondType', 'Bond Type'],
            ['bondValue', 'Bond Value'],
            ['bondTenor', 'Bond Tenor'],
            ['submissionDate', 'Bond Submission Date'],
            ['startDate', 'Bond Start Date'],
            ['endDate', 'Bond End Date']
        ];
        const missing = required.find(([id]) => !$(id).value.trim());
        if (missing) {
            $(missing[0]).focus();
            api.showMessage($('pageMessage'), `${missing[1]} is required before the RFQ can be marked Ready.`, 'error');
            return false;
        }

        if (Number($('contractValue').value) < 0 || Number($('bondValue').value) < 0) {
            api.showMessage($('pageMessage'), 'Contract Value and Bond Value must be zero or greater.', 'error');
            return false;
        }
        if ($('endDate').value < $('startDate').value) {
            $('endDate').focus();
            api.showMessage($('pageMessage'), 'Bond End Date cannot be earlier than Bond Start Date.', 'error');
            return false;
        }
        return true;
    }

    function toggleNotes() {
        const content = $('notesContent');
        const isHidden = content.hidden;
        content.hidden = !isHidden;
        $('toggleNotes').textContent = isHidden ? '-' : '+';
        $('toggleNotes').setAttribute('aria-expanded', String(isHidden));
    }

    async function uploadSelectedFiles() {
        const inputs = [...document.querySelectorAll('[data-document-type]')];
        for (const input of inputs) {
            const file = input.files[0];
            if (!file)
                continue;
            const form = new FormData();
            form.append('documentType', input.dataset.documentType);
            form.append('file', file);
            await api.request(`/api/surety-bond/quotes/${quote.quoteId}/documents`, {
                method: 'POST',
                body: form
            });
            input.value = '';
        }
    }

    function renderDocuments(documents) {
        const list = $('documentList');
        list.replaceChildren();
        if (documents.length === 0) {
            const empty = document.createElement('li');
            empty.className = 'surety-help';
            empty.textContent = 'No supporting documents uploaded.';
            list.appendChild(empty);
            return;
        }

        for (const uploadedDocument of documents) {
            const item = document.createElement('li');
            const name = document.createElement('span');
            name.textContent = `${displayType(uploadedDocument.documentType)} - ${uploadedDocument.originalFileName}`;
            const actions = document.createElement('span');
            const download = document.createElement('button');
            download.className = 'surety-button secondary';
            download.type = 'button';
            download.textContent = 'Download';
            download.dataset.action = 'download';
            download.dataset.documentId = uploadedDocument.documentId;
            const remove = document.createElement('button');
            remove.className = 'surety-button danger';
            remove.type = 'button';
            remove.textContent = 'Remove';
            remove.dataset.action = 'remove';
            remove.dataset.documentId = uploadedDocument.documentId;
            actions.append(download, remove);
            item.append(name, actions);
            list.appendChild(item);
        }
    }

    async function handleDocumentAction(event) {
        const button = event.target.closest('button[data-action]');
        if (!button || !quote)
            return;
        let showLoader = false;
        try {
            const url = `/api/surety-bond/quotes/${quote.quoteId}/documents/${button.dataset.documentId}`;
            if (button.dataset.action === 'download') {
                api.setLoader(true, 'Downloading document...');
                showLoader = true;
                await api.download(url);
                api.showMessage($('pageMessage'), 'Supporting document downloaded.', 'success');
            } else if (button.dataset.action === 'remove' &&
                await api.confirm('Remove Document', 'Remove this supporting document?', 'Remove')) {
                api.setLoader(true, 'Removing document...');
                showLoader = true;
                await api.request(url, { method: 'DELETE' });
                quote = await api.json(`/api/surety-bond/quotes/${quote.quoteId}`);
                renderDocuments(quote.documents || []);
                api.showMessage($('pageMessage'), 'Supporting document removed.', 'success');
            }
        } catch (error) {
            api.showMessage($('pageMessage'), error.message, 'error');
        } finally {
            if (showLoader)
                api.setLoader(false);
        }
    }

    function markQuoteChanged() {
        if (saving)
            return;
        hasUnsavedChanges = true;
        updateActionButtons();
    }

    function updateActionButtons() {
        $('saveQuotation').disabled = saving;
        $('saveQuotation').textContent = saving
            ? 'Saving...'
            : quote ? 'Update Quotation' : 'Save Quotation';
        $('generateSlip').disabled = saving;
        $('cancelQuotation').disabled = saving;
    }

    async function cancelQuotation() {
        if (saving)
            return;

        if (hasUnsavedChanges &&
            !await api.confirm('Discard Changes', 'You have unsaved changes. Discard them and return to quotations?', 'Discard Changes'))
            return;

        hasUnsavedChanges = false;
        location.href = '/SuretyBond/surety-bond-quotation-register.html';
    }

    function displayType(value) {
        return ({
            TenderDetails: 'Tender details',
            Corrigendum: 'Corrigendum',
            DraftBondWording: 'Draft bond wording',
            NFA: 'NFA'
        })[value] || value;
    }
})();
