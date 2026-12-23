---
key: credential-types
title: Document type catalog
roles: [Shore Operations, Tenant Admin]
permissions: [crew.certificate.read, crew.certificate.write, crew.catalog.govern]
related: [people-workspace, crew-competence, crew-eligibility]
screenshots: []
reviewed: false
---
## What this page is for
Define your company's personnel document types (STCW certificates of competency, endorsements, training certificates, medical certificate, seafarer's book, passport) in one catalog. The catalog sets the type of documents held by a person; it is not tied to a vessel. The document form on the person card chooses its type only from types published in this catalog.

## Who uses it
- **Crew / HR officer:** writes and edits document type drafts and loads the ready STCW candidate list.
- **Catalog authority:** reviews and publishes or retires a draft; cannot publish a draft they wrote.
- **Other users:** view the catalog.

## Before you start
- Writing a draft needs the personnel document write right; publishing and retiring need the catalog governance right.
- The ready STCW list is candidate content, not a verified official catalog, and a person must review it before it is published.

## Step by step
1. The list shows all document types; use the state filter to separate draft, published or retired types.
2. With **New document type** enter the code, name, group, STCW reference, default validity (months), whether it may have no expiry, whether an endorsement is required, notice days and the codes it substitutes. The code cannot be changed later.
3. Optionally use **Load candidate STCW types** to add 30 STCW document types as drafts; codes already in the catalog are skipped.
4. Open a draft and complete it with **Edit draft**.
5. Another catalog authority reviews the draft and chooses **Publish** with a reason; a published type becomes selectable in the document form on the person card.
6. **Retire** a type that is no longer used, with a reason; close an unneeded draft with **Cancel draft**.

## What the states mean
- **Draft:** the type cannot be selected yet; it can be edited.
- **Published:** the type can be selected in the person document form; its content cannot change.
- **Retired:** not offered for new documents; existing documents that carry it are kept.
- **Cancelled:** the draft was closed without ever being published.
- **Candidate content, unverified:** the type came from the ready list; a person must review it.

## What you cannot do / caution
- You cannot publish a type you wrote or edited; the four-eyes rule applies.
- A published type cannot be edited; retire it and publish a new type instead.
- The catalog alone never shows that a document is valid or a person is fit for duty; an authorised person, not the system, makes that decision.
- Every change is written to the action history.

## If something goes wrong
- **Another draft or published type already uses this code:** choose another code.
- **This document type cannot be edited:** the type is no longer a draft; retire it and publish a new one.
- **All candidate types are already in the catalog:** there is no new candidate type to add.
- **Record changed by someone else:** refresh the page and try again.

## Related pages
