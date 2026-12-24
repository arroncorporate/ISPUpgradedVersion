window.PortalConfig = Object.freeze({
    apiBaseUrl: "", // Same-origin API. Change only if API is hosted elsewhere.
    endpoints: {
        // rfqs: "/api/cgl/insurance-company/rfqs",
        rfqs: "/api/insurance-company-rfq/rfqs?productCode=ALL",
        cglQuote: id => `/api/cgl/quotes/${encodeURIComponent(id)}`,
        cglClauses: "/api/cgl/lookups/clauses?type=Clause",
        cglSpecialRequirements: "/api/cgl/lookups/clauses?type=SpecialRequirement",
        saveCglResponse: assignmentId =>
            `/api/cgl/insurance-company/rfqs/${encodeURIComponent(assignmentId)}/response`,
        getCglResponse: assignmentId =>
            `/api/cgl/insurance-company/rfqs/${encodeURIComponent(assignmentId)}/response`,
        earSlip: "/EngineeringAboveGenerateSlip/Data",
        peeiSlip: "/api/peei/slip",
        saveRfqResponse: assignmentId =>
            `/api/insurance-company-rfq/rfqs/${encodeURIComponent(assignmentId)}/response`,
        getRfqResponse: assignmentId =>
            `/api/insurance-company-rfq/rfqs/${encodeURIComponent(assignmentId)}/response`,

        submittedIarRfqs: "/api/insurance-company-rfq/submitted-iar",

        insuranceQueries: {
            create: responseId =>
                `/api/insurance-company-queries/responses/${encodeURIComponent(responseId)}`,
            history: responseId =>
                `/api/insurance-company-queries/responses/${encodeURIComponent(responseId)}`,
            reply: queryId =>
                `/api/insurance-company-queries/${encodeURIComponent(queryId)}/messages`
        },
    },

    // loginUrl: "./login.html",
    loginUrl: "/AdminLogin.html",
    logoutUrl: "" // Set this to the real server logout endpoint when available.
});