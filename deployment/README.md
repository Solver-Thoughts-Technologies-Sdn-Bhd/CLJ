# State and e-JT deployment

Use the complete `ejt_db_integration` branch. It includes the State Legislation branch. This deployment targets an existing initialized XMLTagger PostgreSQL 14+ database with working user management, lookup tables and authentication. It does not bootstrap a blank installation.

1. Preserve any in-memory e-JT content you need before stopping the old app. There is no automatic import of demo or unsaved in-memory issues.
2. Back up the target database. Use the same database and owning migration role as your existing XMLTagger deployment. Run **State_Install.sql** and then **EJT_Install.sql**, each as a complete script. These replace the separate State menu and table steps. Skip the verification SQL in production.
3. Deploy the updated solution and sign in again. Both modules use the existing DefaultConnection. If a separate runtime role is used, it needs schema usage, table read/write and sequence rights for these schemas and function execution for e-JT. The scripts do not change grants. Review the existing Menu Management roles before rollout. State defaults give other roles view access including PDF download.
4. Verify State Legislation Tagger and State Records. Select Save to State Records when saving. Constitution and Subsidiary are disabled. Enhancement means amending enactments. Schedule tables still require manual review.
5. Verify e-JT Dashboard, Issues, Approvals and Email Blast. Create an issue, upload a PDF, save a draft, return it with feedback and approve the revised issue. Verify the downloaded PDF and the dashboard after a restart. Edits use the current revision. Reload when another user has saved a newer version.

## Email

Email Blast now sends real messages. It uses XMLTagger's existing active SMTP configuration. Confirm the sender and recipients before queuing. Each approved issue is sent as HTML to each address separately. The worker picks up pending rows on startup. The database records failures. Check provider logs before handling an interrupted Sending row or manually resubmitting. Approved issues with distribution history are retained.

## Verification scope

The combined installers ran twice on an isolated PostgreSQL server with the existing XMLTagger lookup defaults. Synthetic documents exercised both HTTP workflows. A loopback SMTP sink verified delivery and duplicate suppression. No production data, credentials or SMTP servers were used for tests. A fresh EF-only database without the baseline lookup defaults needs the original XMLTagger setup first.
