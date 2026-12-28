# KEEPER staff UI coverage

This source inventory covers 93 Razor page files and 58 supporting views under RazorPagesMovie/Pages and RazorPagesMovie/Areas/Identity/Pages. It records markup in the page itself, including conditional branches. Shared partials, injected navigation and script-generated controls can add more. An inherited layout can still use classic mode. This is not a record of signed-in browser visits.

## What to verify

- Switch hotel colour in property settings. Check the header, search, menu, tables, empty states, reservation drawer, billing actions and account screens in both display modes. Check a second hotel for isolation. Before authentication, branding uses the configured sign-in property when available. Keep status colours meaningful.
- Test a long single-select with Find, keyboard selection and Escape. Native selects remain available. The helper targets standard Bootstrap selects with at least eight choices outside labels, input groups and the planner. Date fields keep browser-specific calendars and constraints.
- Submit a record with validation errors, cancel confirmation, then confirm once. Check the clicked handler, back navigation, inline errors and success message. Try leaving an edited record and then resetting it. Ordinary staff POST forms use browser unload warnings. Account security, custom editors and folio workflows need separate checks. The double-submit guard is client-side only.
- Check the warning near the staff idle deadline, interaction reset and the redirect to login. Activity resets the screen timer only. Server authentication still determines session validity.
- Test interrupted invoice finalization and reload the saved state before retrying. Check printable documents, guest booking pages and error pages independently of staff styling. Test keyboard navigation, 200% zoom and touch with a representative property.

## Repeatable checks

Run from the repository root with Playwright and Chromium available. Set CHROMIUM_PATH for an external Chromium installation.

    node tests/browser/desk-controls.cjs
    node tests/browser/page-progress.cjs
    node tests/browser/desk-search.cjs

These fixtures cover shared behaviour. Run the authenticated browser suites described in tests/browser/README.md on an isolated SQL test database before operational sign-off.

## Source inventory

| File | Explicit layout assignments | Forms | Tables | Selects |
| --- | --- | ---: | ---: | ---: |
| Areas/Identity/Pages/Account/AccessDenied.cshtml | null | 0 | 0 | 0 |
| Areas/Identity/Pages/Account/ConfirmEmail.cshtml | Inherited | 0 | 0 | 0 |
| Areas/Identity/Pages/Account/ConfirmEmailChange.cshtml | Inherited | 0 | 0 | 0 |
| Areas/Identity/Pages/Account/ExternalLogin.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/ForgotPassword.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/ForgotPasswordConfirmation.cshtml | Inherited | 0 | 0 | 0 |
| Areas/Identity/Pages/Account/Lockout.cshtml | Inherited | 0 | 0 | 0 |
| Areas/Identity/Pages/Account/Login.cshtml | null | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/LoginWith2fa.cshtml | "/Areas/Identity/Pages/Account/_VerificationLayout.cshtml" | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/LoginWithRecoveryCode.cshtml | "/Areas/Identity/Pages/Account/_VerificationLayout.cshtml" | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Logout.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/ChangePassword.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/DeletePersonalData.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/Disable2fa.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/DownloadPersonalData.cshtml | Inherited | 0 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/Email.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/EnableAuthenticator.cshtml | "/Areas/Identity/Pages/Account/_FactorLayout.cshtml" | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/ExternalLogins.cshtml | Inherited | 2 | 1 | 0 |
| Areas/Identity/Pages/Account/Manage/GenerateRecoveryCodes.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/Index.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/PersonalData.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/ResetAuthenticator.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/SetPassword.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/ShowRecoveryCodes.cshtml | "/Areas/Identity/Pages/Account/_FactorLayout.cshtml" | 0 | 0 | 0 |
| Areas/Identity/Pages/Account/Manage/TwoFactorAuthentication.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/Register.cshtml | Inherited | 2 | 0 | 0 |
| Areas/Identity/Pages/Account/RegisterConfirmation.cshtml | Inherited | 0 | 0 | 0 |
| Areas/Identity/Pages/Account/ResendEmailConfirmation.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/ResetPassword.cshtml | Inherited | 1 | 0 | 0 |
| Areas/Identity/Pages/Account/ResetPasswordConfirmation.cshtml | Inherited | 0 | 0 | 0 |
| Areas/Identity/Pages/Error.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Accommodation/Create.cshtml | Inherited | 1 | 0 | 2 |
| Pages/Accommodation/Edit.cshtml | Inherited | 1 | 0 | 2 |
| Pages/Accommodation/Facilities.cshtml | Inherited | 1 | 0 | 0 |
| Pages/Accommodation/Legacy.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Accommodation/Occupancy.cshtml | Inherited | 1 | 0 | 0 |
| Pages/Accommodation/Types.cshtml | Inherited | 2 | 0 | 0 |
| Pages/Accommodation/Units.cshtml | Inherited | 1 | 1 | 0 |
| Pages/Availability/Index.cshtml | Inherited | 1 | 0 | 3 |
| Pages/BeverageData/Create.cshtml | Inherited | 1 | 0 | 1 |
| Pages/BeverageData/Delete.cshtml | Inherited | 1 | 0 | 0 |
| Pages/BeverageData/Details.cshtml | Inherited | 0 | 0 | 0 |
| Pages/BeverageData/Edit.cshtml | Inherited | 1 | 0 | 1 |
| Pages/BeverageData/Index.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Billing/Create.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Billing/Index.cshtml | null, null | 9 | 2 | 1 |
| Pages/BookingRequests.cshtml | null | 4 | 1 | 3 |
| Pages/Calender/CalenderView.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Catalogue.cshtml | Inherited | 3 | 0 | 0 |
| Pages/Error.cshtml | null | 0 | 0 | 0 |
| Pages/Expenses.cshtml | Inherited | 8 | 0 | 5 |
| Pages/Finalized/Index.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Finance.cshtml | Inherited | 3 | 2 | 5 |
| Pages/FoodData/Create.cshtml | Inherited | 1 | 0 | 2 |
| Pages/FoodData/Delete.cshtml | Inherited | 1 | 0 | 0 |
| Pages/FoodData/Details.cshtml | Inherited | 0 | 0 | 0 |
| Pages/FoodData/Edit.cshtml | Inherited | 1 | 0 | 2 |
| Pages/FoodData/Index.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Homepage/Index.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Index.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Inventory.cshtml | Inherited | 5 | 0 | 2 |
| Pages/Join.cshtml | Inherited | 2 | 0 | 0 |
| Pages/Occasions.cshtml | Inherited | 2 | 1 | 0 |
| Pages/Privacy.cshtml | Inherited | 0 | 0 | 0 |
| Pages/PropertySettings.cshtml | Inherited | 8 | 1 | 1 |
| Pages/RatePlans.cshtml | Inherited | 1 | 1 | 1 |
| Pages/Reports.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Reserve/Agreements.cshtml | Inherited | 3 | 1 | 4 |
| Pages/Reserve/Amend.cshtml | Inherited | 1 | 0 | 0 |
| Pages/Reserve/Blocks.cshtml | Inherited | 2 | 0 | 1 |
| Pages/Reserve/Builder.cshtml | Inherited | 0 | 0 | 8 |
| Pages/Reserve/Care.cshtml | Inherited | 1 | 0 | 1 |
| Pages/Reserve/Create.cshtml | Inherited | 1 | 0 | 3 |
| Pages/Reserve/Day.cshtml | Inherited | 1 | 1 | 0 |
| Pages/Reserve/Delete.cshtml | Inherited | 2 | 1 | 0 |
| Pages/Reserve/Details.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Reserve/Edit.cshtml | Inherited | 2 | 1 | 1 |
| Pages/Reserve/Guests.cshtml | Inherited | 5 | 0 | 0 |
| Pages/Reserve/Holds.cshtml | Inherited | 2 | 0 | 0 |
| Pages/Reserve/Index.cshtml | Inherited | 0 | 0 | 0 |
| Pages/Reserve/Mixed.cshtml | Inherited | 2 | 0 | 2 |
| Pages/Reserve/Tentative.cshtml | Inherited | 4 | 0 | 1 |
| Pages/Staff.cshtml | Inherited | 6 | 1 | 3 |
| Pages/Stock.cshtml | Inherited | 8 | 0 | 10 |
| Pages/Test/Req.cshtml | Inherited | 0 | 0 | 0 |
| Pages/ThirdParty/Create.cshtml | Inherited | 1 | 0 | 0 |
| Pages/ThirdParty/Delete.cshtml | Inherited | 1 | 0 | 0 |
| Pages/ThirdParty/Details.cshtml | Inherited | 0 | 0 | 0 |
| Pages/ThirdParty/Edit.cshtml | Inherited | 1 | 0 | 0 |
| Pages/ThirdParty/Index.cshtml | Inherited | 0 | 1 | 0 |
| Pages/Transactions.cshtml | Inherited | 0 | 1 | 0 |
| Pages/TypeRates.cshtml | Inherited | 2 | 1 | 3 |
| Pages/UserManagement/Index.cshtml | Inherited | 1 | 1 | 0 |
