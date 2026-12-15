---
key: training-types
title: Training types
roles: [Tenant Admin, Shore Operations]
permissions: [directory.read, directory.write]
related: [training-plan, crew-competence, competency-pool]
screenshots: []
reviewed: false
---
## What this page is for
Define your company's training type catalog: code, name, category (STCW, company, familiarization or other) and, if known, how many months a completed training stays valid. The catalog is tenant-wide, not tied to a vessel. Competence matrix requirements of type training or familiarization and training plan items refer to a training type by its code.

## Who uses it
- **Tenant administrator / crewing manager:** adds, edits, deletes or deactivates training types.
- **Other users:** view the list.

## Before you start
- Adding and changing training types needs the tenant-wide directory management right.
- Decide your own codes; the product ships no approved STCW catalog.

## Step by step
1. The list shows every training type; use search (code, name), the category and status filters, sorting and export.
2. With **New**, enter a code, a name and a category; validity and notes are optional. The code contains capitals, digits, hyphen, dot or underscore and is unique in the tenant.
3. Leave validity empty when you do not know it: it stays "not recorded" and is never filled in for you.
4. Open a row and use **Edit** to change it.
5. Delete an unused training type with **Delete**; deactivate a type that should no longer be used with **Deactivate** and a reason of 3–500 characters.
6. Reopen an inactive training type with **Reactivate** on its record page.

## What the states mean
- **Active:** the training type is in the catalog.
- **Inactive:** the training type is not deleted; records that use its code keep it.
- **In use:** a competence matrix requirement or a training plan item uses the code. It cannot be deleted and its code cannot be changed.

## What you cannot do / caution
- A training type in use cannot be deleted and keeps its code; deactivate it instead.
- Choosing the STCW category is your company's grouping, not a regulatory approval.
- A training type is not a course approval or a completion record and says nothing about anyone's competence or fitness for duty.
- Every change is written to the action history.

## If something goes wrong
- **This code is already used:** choose another code.
- **This training type is in use; its code cannot be changed:** keep the code and change only the name, or create a new type.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
