Engineering frontend migration
=============================

Engineering static pages are under wwwroot/Engineering:
- index.html
- premium-calc.html
- generate-slip.html
- engineering.css
- quotation.js
- premium-calc.js
- generate-slip.js

The Engineering models, repositories, services, export service and controllers from the uploaded ArronInsurance.Api reference were copied into AdaniUpgradeV1. Program.cs now registers the Engineering services. Controller page routes redirect to static HTML pages; export endpoints remain server-side.

Important validation:
- Build in Visual Studio and resolve any compile errors caused by project-specific namespace/package differences.
- Connect the full existing Engineering form fields to the Save/Update API before production use. The simplified static premium-calc page currently supports ID-based loading and exposes a clear notice rather than submitting an incomplete quotation payload.
- Verify APIList stored-procedure filters and user/session permissions against your database.


Quotation list data-loading fix (2026-10-13):
- engineering-above-quotation.html loads engineering-above-quotation.js.
- The page calls GET /EngineeringAboveRiskQuotation/ApiList on initial load; the API now returns all EAR quotation rows instead of requiring search filters.
- X-Login-Id and X-Login-Type headers are passed using the same browser sessionStorage keys as IAR quotation list.
- Search filters are applied to the loaded rows and Latest/Delete endpoints use the API controller.
