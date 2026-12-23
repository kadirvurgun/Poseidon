# Nozzle public offer and regulatory record content (15.12.2026)

**[N]** = public claim on Nozzle's site or store listing (marketing, not seen working). **[S]** = industry/regulatory standard. `NZ/` = https://nozzlesoft.com/solutions/
Method: sitemap, 68 pages downloaded, the pages cited below read; promo images and app release notes checked.

**Demo: gated.** https://nozzlesoft.com/request-demo/ needs last name, email, company and consent. No open demo or sandbox link found. Nothing submitted. The app asks for a customer "platform address" and login.

## Purchasing
- [N] Requisition (catalogue item, quantity, cost centre, type; auto-request for critical items; onboard quantity, PMS equipment and item history visible) → RFQ to several suppliers → portal quotes → normalised side-by-side comparison → award to PO → purchase despatch → goods receipt. NZ/maritime-procurement-management-software/ , NZ/purchase-order-management-software/ , NZ/maritime-rfq-quotation-software/
- [N] Budget check on the requisition; approval limits, templates and audit log; approval-time dashboard; receipt discrepancy flag; receipt updates stock; quote import by CSV/Excel/API; ShipServ and SeaProc prices; defect claims raised by crew.
- [S] Three-way match: invoice unit price against PO, quantity against product receipt; tolerance as percentage and/or amount; discrepancies can require approval before posting. https://learn.microsoft.com/en-us/dynamics365/finance/accounts-payable/three-way-matching-policies

## Supplier portal
- [N] Secure link; receive RFQ, submit and update quote, share documents; record of who was asked and who answered. Evaluation after each order by vessel and office, with configurable questions, reminders and history (quality, delivery, price). NZ/supplier-platform-software/

## Inventory
- [N] IMPA search, custom items, ready catalogues; vessel proposes new material → office approves; multi-level storage locations per vessel; min/max per item and vessel; item, part, drawing and internal numbers; UN class and critical flags; FIFO value in base currency; stocktake with adjustments; movement history linked to work orders and purchasing; low stock → requisition. NZ/stock-control-software/ , NZ/maritime-inventory-management-software/
- [N] IHM Part I: hazardous substance by location/installation, MD + SDoC or Zero Declaration on the purchase line, no hard delete, date-ranged export. NZ/ihm-inventory-hazardous-materials-software/

## Finance
- [N] Budget year → cost centre → period split → groups; committed, actual, remaining, utilisation; deviation alerts; forecast. NZ/maritime-budget-cost-control-software/
- [N] Payables and receivables; invoice linked to PO and budget; pending/approved/overdue; due-date alerts; approval routes by ship, department or amount; credit notes linked to invoices; refunds; live FX to a base currency; Excel/PDF/email reports. NZ/ship-financial-management-software/
- [N] Copy previous year's budget plan; row locking. https://nozzlesoft.com/blog/discover-the-future-of-maritime-software-3/

## Payroll and crew expense
- [N] Wage scale per seafarer → gross pay: basic, bonuses, leave pay, subsistence, overtime; part-month pro-rating; Statement of Cash (advances, slop chest, expenses); deductions and extra earnings; payslip generate → approve → archive; bank transfer file. **Nozzle states it does not calculate statutory net tax or social security.** NZ/crew-payroll-software/
- [S] MLC account at least monthly: payments due, amounts paid, wages, additional payments, and exchange rate where currency/rate differs from that agreed. UK implementation adds name, date of birth, discharge book no., capacity, period, amounts payable, type and amount of each deduction; a final account within one month of termination; allotments sent on time to the nominated person. https://www.gov.uk/government/publications/mgn-478-m-maritime-labour-convention-2006-seafarers-wages/mgn-478-m-amendment-1-maritime-labour-convention-2006-seafarers-wages

## Crew
- [N] Assignment/relief planning warns on overlap and missing or expiring qualifications; missing-certificate list by competency; 30/60/90-day colours; seafarer portal for updating own certificates; contracts (company and ITF templates); FAL 4 and 5 crew lists. NZ/crew-management-software/ , NZ/crew-planning-software/
- [N] Work/rest: plan by crew or by rank template; rolling 10 h/24 h and 77 h/7 day checks, maximum two rest periods; holiday calendar; overtime; Record of Hours of Rest. NZ/crew-work-and-rest-hours-software/
- [N] Appraisal: 1–5 per question plus comment; rehire, promotion and remarks; same-rank comparison; link to training. NZ/crew-appraisal-software/

## Energy and emissions
- [N] One noon/log entry feeds EU/UK MRV, IMO DCS, CII, EU ETS, FuelEU and EEOI; mismatch alerts; "one click" THETIS-MRV transfer. NZ/vessel-operation-management-software/ , https://nozzlesoft.com/maritime-needs/eu-mrv/ . **The dedicated page is an empty placeholder**: NZ/maritime-energy-efficiency-software/
- [S] Attained CII = Σ(fuel × CF) / (capacity × distance); DWT or GT by type. https://wwwcdn.imo.org/localresources/en/KnowledgeCentre/IndexofIMOResolutions/MEPCDocuments/MEPC.352(78).pdf
- [S] Reference = a × Capacity^(−c) (MEPC.353(78)); required = reference × (1 − Z/100); A–E by four boundaries (MEPC.354(78)). Corrections and voyage adjustments: MEPC.355(78), content not reviewed. Tugs are not a listed type in the reference table.
- [S] Z: 2026 11%; 2027 13.625%; 2028 16.25%; 2029 18.875%; 2030 21.5%. https://wwwcdn.imo.org/localresources/en/OurWork/Environment/Documents/MEPC%2083-17-Add.1%20-%20Annex%204.pdf . G1 was amended at MEPC 84 (not read); the CII/SEEMP review runs to 2028. https://www.dnv.com/news/2026/imo-mepc-85-outline-for-an-adjusted-ghg-framework/
- [S] EU ETS: surrender 40% of 2024 emissions in 2025, 70% of 2025 in 2026, 100% from 2027 (for 2026 onward), by 30 September; verified report by 31 March. Intra-EU voyages and port stays 100%, extra-EU voyages 50%. CH4 and N2O from 2026. Offshore ships ≥5,000 GT from 2027; offshore and general cargo 400–5,000 GT are MRV-only since 2025. https://climate.ec.europa.eu/areas-action/transport-decarbonisation/reducing-emissions-shipping-sector/faq-maritime-transport-eu-emissions-trading-system-ets_en
- [S] Proposal only, not law: selected 400–5,000 GT categories in ETS from 2031. https://www.hellenicshippingnews.com/proposed-eu-ets-review-brings-smaller-vessels-into-scope/
- [S] FuelEU: 91.16 gCO2e/MJ reference, −2% 2025, −6% 2030 (https://www.dnv.com/maritime/insights/topics/fueleu-maritime/). Yearly: report 31 January, verified 31 March, bank/borrow/pool 30 April, document and penalty 30 June (https://www.lr.org/en/expertise/maritime-energy-transition/fueleu-regulation/timetable-for-compliance). From search summaries, not the regulation.

## Environmental records
- [N] Digital Garbage Record Book; garbage, sludge, spill, cleaning-chemical and paper logs; monthly/yearly totals; KPI/EPI dashboards; missing or inconsistent entry alerts. NZ/ship-health-safety-environment-quality/ . No claim found for Oil Record Book, ODS, NOx, changeover or sewage books.
- [S] Garbage, MEPC.277(70). Part I: A plastics, B food, C domestic, D cooking oil, E incinerator ash, F operational, G carcasses, H fishing gear, I e-waste. Part II: J non-HME, K HME cargo residue. Entry: date/time; port, facility, ship or position; category; m³; officer signature; master signs page. Incineration: start/stop time and position. Cargo residue to sea: start/stop position. Loss: water depth if known, reason. Keep reception receipt. https://www.mardep.gov.hk/filemanager/en/share/publications/pdf/marpol_garbage_one.pdf , https://www.mardep.gov.hk/filemanager/en/share/publications/pdf/marpol_garbage_two.pdf
- [S] Oil Record Book I. A ballasting/cleaning fuel tanks; B discharge of that water; C 11.1–11.4 sludge inventory and manual collection, 12.1–12.4 disposal (shore, tank, incinerator, other); D 13–15 manual bilge (quantity, start/stop, method/position); E 16–18 automatic; F 19–21 filter failure, restored, reason; G 22+ accidental; H 26.1–26.4 bunkering; I general/late entries. Correct by single strike-through, signed and dated; officer signs entry, master signs page. https://www.westpandi.com/getmedia/66fb9134-63d6-4d36-8997-d9bce7fa2ccf/736-Rev-2.pdf ; A/B wording: https://www.law.cornell.edu/cfr/text/33/151.25 . Bilge-evaporation changes to the book from 1 July 2028 (DNV MEPC 85 link above).
- [S] ODS in kg: recharge, repair, deliberate/non-deliberate discharge, to shore, supply. Changeover: low-sulphur volume per tank, date, time, position, at completion before ECA entry and start after exit. 2010 text: https://www.irishstatutebook.ie/eli/pdf/2010/en.si.2010.0313.pdf
- [S] NOx Tier III area: engine tier and on/off status at entry, and changes inside. https://wwwcdn.imo.org/localresources/en/KnowledgeCentre/IndexofIMOResolutions/MEPCDocuments/MEPC.321%2874%29.pdf
- [S] Sewage: comminuted and disinfected >3 nm (or approved treatment plant); untreated >12 nm, en route, ≥4 kn, approved rate (https://www.imo.org/en/OurWork/Environment/Pages/Sewage-Default.aspx). A mandatory sewage record book was only agreed in principle at PPR 13; adoption not found (https://www.dnv.com/news/2026/03-statutory-imo-sub-committee-on-pollution-prevention-and-response-ppr13/).

## Drills
- [N] Schedule per vessel, due/overdue alerts, attendees, score, feedback, questionnaire, training notes, debrief, attachments, history. NZ/ship-drill-management-software/ and HSEQ page
- [S] Abandon ship and fire: each crew member monthly; within 24 h of sailing if >25% did not drill on that ship last month; passenger ships weekly. Lifeboat launch 3-monthly (free-fall 6-monthly). Enclosed space 2-monthly. New-joiner training within 2 weeks. Emergency steering 3-monthly: local control, bridge communication, alternative power. https://www.nautinst.org/static/095339d6-8534-4630-a725c69f502dd9b5/HE01195-SOLAS-onboard-drill-requirements.pdf
- [S] Log date, type, craft launched; if a full drill was not held, why and what was done. https://www.gov.uk/government/publications/mgn-71-mf-amendment-1-musters-drills-on-board-training-and-instructions-and-decision-support-systems/mgn-71-amendment-1-annex

## ISM documents and master's review
- [N] Folder library, content search, labels, role/vessel permissions, version compare, approval, Word/Excel/PDF/PPT, offline forms with deadlines, e-signature. NZ/ism-document-management-software/
- [N] Master's review: step form → recommendation linked to controlled document → tracked to closure → archive. NZ/sms-revision-recommendation-software/
- [S] ISM 5.1.5: master reviews the SMS and reports deficiencies ashore. 12.1: audits every ≤12 months (+3 exceptional); 12.3 effectiveness evaluation; 12.5 auditor independence; 12.6 results to responsible staff; 12.7 timely correction. Use the current IMO text for paragraph numbers. https://safety4sea.com/wp-content/uploads/ISM-Code/ISM%20Code%202015%20with%20cover.pdf

## Risk and MOC
- [N] Risk: template library with revisions; people/environment/asset/reputation; initial and residual score; control owner by rank; high risk → approval; link to work orders, MOC and incidents; crew suggest template changes. Matrix size not published. NZ/maritime-risk-assessment-software/
- [N] MOC: request → simple/detailed risk → impact (department, vessel, process) → approval → tasks with deadlines → archive. NZ/management-of-change-software/

## BI, mobile, ERP, notifications
- [N] BI: KPI/EPI, trends, and dashboards for energy, PMS, HSEQ, purchasing, finance and crew. No self-service report builder found. NZ/maritime-business-intelligence/
- [N] Mobile iOS/Android: inbox, push, approvals, offline inspections, requisition/RFQ/PO, invoices, budget, HSEQ records, crew cash/expense/payroll/appraisal, documents; biometric login, trusted-device code, Microsoft sign-in. https://apps.apple.com/tr/app/nozzlesoft/id1664836505 , https://play.google.com/store/apps/details?id=com.management.nozzle
- [N] ERP: SAP, Dynamics, IFS, Oracle, Logo; API documents on engagement; barcode, IoT, weather, manning agencies. https://nozzlesoft.com/services/nozzle-integration-services/
- [N] Notifications: in-app, push, email; rules choose recipients and interval. No timed escalation to a next approver found.

## Not verified
- Any real Nozzle screen, exact field list, status name or matrix: site images are illustrations. YouTube shows two videos; not watched.
- ILO's own MLC A2.2 text, SOLAS originals and the FuelEU regulation did not load; secondary sources used.
- Record-book retention periods under MARPOL, current consolidated Annex VI text, and flag-specific rules for tugs.
