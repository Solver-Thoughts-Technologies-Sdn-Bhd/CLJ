# State Legislation review

The two pages use the existing sign-in and screen permissions. The tagger calls the shared state enactment parser directly. It never posts to the Federal save endpoint. Existing pages and stored records remain unchanged.

## Deployment

Review both PostgreSQL scripts in `XMLAutoTagger.Infrastructure/Persistence/Sql` against an initialized XMLTagger installation before applying them. Neither runs automatically. Confirm that any existing `state` tables have compatible definitions. CREATE TABLE IF NOT EXISTS does not reconcile an older layout.

1. `State_Legislation_Tables_V1.sql` creates the state schema, 13 state codes, four document types and the archive tables. The application role needs schema usage and read, insert and update access for the archive.
2. `State_Legislation_Menu_V1.sql` adds the two screens to the existing user_mgmt menu registry. New screens follow application defaults. Admin gets admin access, editors and senior editors get edit access, and other roles get view access including PDF downloads. Review permissions before deployment.
3. Sign in again and check State Legislation Tagger and State Records. No previously saved Federal records are reclassified.

## Acceptance checks on a test installation

- Open `/StateLegislation`. Select the issuing state and language. Preview an Enactment and an Enactment Enhancement (interpreted as a state amendment). Check title, year, sections and XML download. Saving defaults to off.
- Verify the wrong state, wrong type and Federal PDFs fail. Check both English and Malay. Verify schedules manually because the shared parser skips schedule tables. Constitution and Subsidiary are disabled pending sample mappings. Their type codes and storage are reserved.
- With edit access, save a multi-instrument PDF of the same type. Check that one source PDF is linked to all records. A duplicate active XML filename rolls back the entire upload.
- At `/StateLegislation/Records`, filter, open a record, download its source and XML, edit the title, add review notes and verify a stale review is rejected. Delete is a soft delete. Verify view-only users cannot save or review.
- The existing application initializes its shared database on startup. Run the isolated tests below for a check without starting the application.

```sh
dotnet test XMLAutoTagger.Tests --filter FullyQualifiedName~StateArchiveTests
```
