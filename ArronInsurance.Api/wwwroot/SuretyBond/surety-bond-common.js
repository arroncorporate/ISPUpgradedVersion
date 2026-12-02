(function () {
    'use strict';

    const token = () =>
        sessionStorage.getItem('authToken') ||
        localStorage.getItem('authToken') ||
        '';

    function initializeHeader() {
        const userName = sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID');
        const welcome = document.getElementById('welcomeUser');
        if (welcome && userName)
            welcome.textContent = `Welcome ${userName}`;

        const logout = document.getElementById('logoutBtn');
        if (logout) {
            logout.addEventListener('click', () => {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
            });
        }

        if (!token())
            window.location.replace('/AdminLogin.html');
    }

    async function request(url, options = {}) {
        const headers = new Headers(options.headers || {});
        headers.set('Authorization', `Bearer ${token()}`);
        if (options.body && !(options.body instanceof FormData) && !headers.has('Content-Type'))
            headers.set('Content-Type', 'application/json');

        const response = await fetch(url, { ...options, headers });
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        if (!response.ok) {
            let message = `Request failed (${response.status}).`;
            try {
                const error = await response.json();
                message = error.message || error.title || message;
            } catch (error) {
                console.warn('Unable to parse the Surety API error response.', error);
            }
            throw new Error(message);
        }
        return response;
    }

    async function json(url, options = {}) {
        const response = await request(url, options);
        if (response.status === 204)
            return null;
        return response.json();
    }

    async function download(url) {
        const response = await request(url);
        const blob = await response.blob();
        const disposition = response.headers.get('Content-Disposition') || '';
        const match = /filename\*?=(?:UTF-8''|["']?)([^;"']+)/i.exec(disposition);
        const filename = match
            ? decodeURIComponent(match[1].replace(/["']/g, '').trim())
            : 'SuretyBond-RFQ';
        const objectUrl = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = objectUrl;
        link.download = filename;
        document.body.appendChild(link);
        link.click();
        link.remove();
        window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
    }

    function showMessage(element, message, kind = '', title, showPopup = true) {
        element.textContent = message;
        element.className = `surety-message${kind ? ` ${kind}` : ''}`;
        element.hidden = !message;
        if (!message || !showPopup)
            return;

        const isSuccess = kind === 'success';
        const popupTitle = title || (isSuccess ? 'Success' : 'Cannot Continue');
        if (window.Swal) {
            window.Swal.fire({
                icon: isSuccess ? 'success' : kind === 'warning' ? 'warning' : 'error',
                title: popupTitle,
                text: message
            });
        } else {
            window.alert(`${popupTitle}: ${message}`);
        }
    }

    async function confirm(title, message, confirmButtonText = 'Continue') {
        if (!window.Swal)
            return window.confirm(message);
        const result = await window.Swal.fire({
            icon: 'question',
            title,
            text: message,
            showCancelButton: true,
            confirmButtonText,
            cancelButtonText: 'Cancel',
            confirmButtonColor: '#0739b8'
        });
        return result.isConfirmed;
    }

    function formatDate(value) {
        if (!value)
            return '';
        const date = new Date(value);
        return Number.isNaN(date.getTime()) ? '' : date.toLocaleDateString();
    }

    function formatAmount(value) {
        if (value === null || value === undefined || value === '')
            return '';
        return new Intl.NumberFormat(undefined, { maximumFractionDigits: 2 }).format(Number(value));
    }

    function setLoader(visible, message = 'Loading...') {
        const loader = document.getElementById('suretyPageLoader');
        if (!loader)
            return;

        const label = document.getElementById('suretyPageLoaderText');
        if (label)
            label.textContent = message;
        loader.hidden = !visible;
    }

    window.SuretyBond = {
        request,
        json,
        download,
        showMessage,
        confirm,
        formatDate,
        formatAmount,
        setLoader,
        initializeHeader
    };

    document.addEventListener('DOMContentLoaded', initializeHeader);
})();
