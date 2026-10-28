# IAR Insurance Company Portal - Ready-to-paste UI files

## Files
- `index.html` - page markup and the three tabs
- `styles.css` - responsive blue/white portal styling
- `app.js` - sample row data, tab switching, Agreed/Remark controls and demo button behaviour

## How to preview
1. Extract this ZIP into a new folder.
2. Open `index.html` in Chrome or Edge.
3. Use the three tabs: RFQ-IAR, IAR Annexure 1, and IAR Claim exp.

## Important before production
- The row values are demonstration/sample values transcribed from the screenshots. Verify all labels, row counts, values, formulas and totals against the actual workbook `IAR_GenerateSlip_15.xlsx`.
- This is a front-end UI only. Save as Draft uses browser `sessionStorage` for demonstration. Submit Response validates the overall remark and prints a payload to the browser console; it does NOT send data to Adani or save to SQL Server.
- Replace sample values with data from your authorized backend API.
- Add backend endpoints for fetching the RFQ, saving drafts, uploading files, submitting responses to the correct Adani RFQ, recording version history, and sending the email notification.
- Validate and authorize every request on the server. Do not trust `rfqNo`, user IDs or company IDs from the browser alone.
- No database schema changes are included.


## Submitted RFQ screen
- Click `Submitted RFQ` in the left navigation to open the list.
- Includes sample records, search, status filter, View History, and Reopen/Edit (disabled for Closed rows).
- Data is sample/demo only. Replace `submittedRfqs` in `app.js` with the actual API response.
- Reopen/Edit currently selects the RFQ header and returns to the RFQ screen; it does not fetch or persist real response details.


## Dashboard navigation (latest update)
- `index.html` now opens on the Dashboard.
- Dashboard has two large cards: RFQ and Submitted RFQ.
- Click RFQ to open the RFQ-IAR / IAR Annexure 1 / IAR Claim exp. response screen.
- Click Submitted RFQ to see the submitted list, status filters, and View History.
- Sidebar RFQ and Submitted RFQ links also navigate to the corresponding screens.
- The cards and submitted list use sample data; connect the approved APIs for live data and submission.


## Multiple-product RFQ list (latest update)
- Dashboard RFQ card opens the RFQ list.
- Sample products include IAR, CGL, Marine, EAR, SAT and PEEI.
- Search, product filter, status filter and View actions are included.
- View on IAR opens the existing three-tab IAR form. Other products open a generic starter form that must be replaced with their actual quote-slip fields.
- Sample records are in `rfqRecords` inside `app.js`; replace them with the approved API response.
- Draft and submit actions are demo-only until connected to backend APIs.


## Adani-inspired theme
- This version uses a charcoal/black, red-orange, white and light-grey corporate palette inspired by Adani branding.
- If your organization has an official Adani brand guideline or exact HEX colors, replace the CSS variables in styles.css to match it precisely.
\n\n## Adani logo-inspired colour theme\n- Deep blue (#003B70 / #075A9C) with orange accent (#F36F21), white and cool light grey.\n- Inspired by logo colours; not an official brand guideline reproduction.\n

## Adani-inspired blue-purple-pink theme update
- Updated header, sidebar, dashboard cards, buttons, tabs, tables and background with logo-inspired blue, purple and pink gradients.
- Original HTML and JavaScript workflow remains unchanged.
- These are inspired UI colours, not official brand guideline values.


Theme-only update:
- Only styles.css was changed for the blue-purple-pink Adani-logo-inspired color palette.
- index.html and app.js were retained without edits. Existing layout, header contents, controls, navigation, and functionality are unchanged.


## Adani header and logo-inspired UI update
- Added text-based Adani gradient wordmark, hamburger, notification bell, user icon and Logout control to the header.
- Updated portal colors with blue-purple-pink gradient and soft background gradient effects.
- Existing RFQ, Submitted RFQ, IAR tabs and sample workflows remain in place.
- Logo is a text wordmark styled to approximate the reference; replace with an authorized official logo asset if supplied.
