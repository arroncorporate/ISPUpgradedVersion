
(function () {
    'use strict';

    if (!window.msal) {
        console.error("MSAL Browser library is not loaded.");
        return;
    }

    window.msalConfig = {
        auth: {
            clientId: "",
            authority:
                "https://login.microsoftonline.com/", 

            redirectUri: window.location.origin
        },
        cache: {
            cacheLocation: "sessionStorage"
        }
    };

    window.msalReady = (async function () {
        var instance =
            new window.msal.PublicClientApplication(
                window.msalConfig
            );

        await instance.initialize();

        window.msalInstance = instance;

        return instance;
    })();

    window.msalReady.catch(function (error) {
        console.error("MSAL initialization failed:", error);
    });
})();
