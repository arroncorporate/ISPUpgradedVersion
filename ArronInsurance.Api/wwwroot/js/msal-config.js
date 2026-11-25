
(function () {
    'use strict';

    if (!window.msal) {
        console.error("MSAL Browser library is not loaded.");
        return;
    }

    window.msalConfig = {
        auth: {
            clientId: "aef45eea-e71a-47b5-9697-c64a7279c742",
            authority:
                "https://login.microsoftonline.com/f7655f72-686a-4677-beec-fb197f13fd12",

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
