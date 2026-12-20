---
key: fuel-bunker-log
title: Fuel, bunker and ROB
roles: [Chief Engineer, Master]
permissions: [operations.fuel.read, operations.fuel.write]
related: [noon-report, engine-daily-log, port-activity-sof, operational-downtime]
screenshots: []
reviewed: false
---
## What this page is for
The fuel, bunker and ROB page keeps the selected ship's **fuel and bunker declarations** as unverified drafts with their source history. It answers: "What fuel was received or consumed, what ROB did we declare before and after, which BDN, supplier, sample and tank references belong to it, and does the declared ROB chain continue from one record to the next?" The page does not correct quantities, does not calculate emissions and does not establish compliance or verification.

## Who uses it
- **Chief Engineer / engine officers:** to record bunkering, consumption and ROB declarations with their evidence references (13.03 §5).
- **Master:** to follow fuel declarations next to the Master-reviewed noon summaries (13.03 §2).

## Before you start
- **Fields that link to another record** (voyage, supplier, delivery port, tank, evidence) are chosen from a list by name. You need the read permission of that module; without it the form says so and the field can stay Unknown.
- Supplier and port come from the **Supplier list** and the **Port list** of the company (**Parameters and system definitions**, tab **Company rules**). A second person approves them. A tank is equipment of the ship.
- Without a ship the page opens on the records of **every ship you can see**, with a **Vessel** column and filter; opening a row goes to that ship's record. **New** asks which ship the record is for (only ships you may write on). The list shows declared values as entered, never as verified.
- Reading needs `operations.fuel.read`. Creating and saving needs `operations.fuel.write` and edit rights on this ship.
- Times must include date, seconds and Z or an explicit UTC offset; a local time without a timezone is not accepted.

## Step by step
1. Pick a row in the all-ships list, or filter by **Vessel**. **Fuel and ROB records** lists the returned records. Search and the column filters narrow the list.
2. Read **ROB continuity review** below the list when one ship is chosen. It shows the balance (before + received − consumed − after), **Continuity with previous record** and **Review flags** per declared fuel type.
3. Read **Master-reviewed Noon fuel and ROB summaries** as context. They are shown as declared text and are not copied into the ledger.
4. Press **New**. To change a recorded draft, open it and press **Edit**. Fill in **Record and delivery context**, **Quantities and ROB declarations** and **Fuel properties and sample record**. For each field keep a declared value, **Missing** or **Unknown**. **Cancel record** (with a reason) takes a wrong record out of the ROB balance; it stays visible as cancelled, and the ROB review says how many cancelled records were left out.
5. Press **Save draft**. Each save adds a revision to **Recorded revision history**.
6. To start from a saved noon report or engine log, use **Open fuel record from saved source** on that page. The **Linked daily declaration** stays read-only here.

## What the states mean
- **Draft declaration / Unverified draft record:** a person declared the values; nothing is verified.
- **Review required:** the compliance review state of every record; compliance has not been assessed.
- **Pending; verification not established:** the verification review state; no verification exists.
- **No discrepancy detected:** the declared numbers add up. This is not verification.
- **Unknown:** continuity cannot be judged, for example when a value is missing or older history is outside the assessed window. Unknown does not mean "No discrepancy" or "Ready".
- **Missing / Unknown:** separate from zero.

## What you cannot do / caution
- Human review, operational or legal approval, finalization and offline capture are not available on this page.
- The system flags differences for human review; it never corrects a quantity or decides fuel compliance.
- Only the newest 100 records are assessed. Continuity is checked per fuel type over all tanks, also when a record names its tank. A gap is a question for review, not a data error.
- Noon or engine log quantities with an unresolved unit are never converted into received, consumed or ROB values.

## If something goes wrong
- **The linked record is not available to you:** the message starts with the name of the field. Choose that link again; the rest of your draft is kept.
- **"The saved source changed.":** your inputs are kept; explicitly reload or discard before saving again.
- **"Outcome unknown.":** use **Retry exact operational command**; do not retype.
- **"Check the declared values, explicit time offsets and current source permission.":** correct the marked field or keep it Missing or Unknown.
- **Operational source or access unavailable:** use **Retry source read**; if access stays denied, check your role and ship context with your tenant administrator (13.03 §10).

## Related pages
