# 241 rota kapsam durumu — 05.12.2026

Kaynak: PO UAT birleşik raporu (U-01, U-11, U-16, U-17, 9 Ek tarama envanteri); 241 = 13.05 "Modül Ağacı - 196 Ekran" + v6 kapsam matrisinin 45 ek rotası.
Tablo, `frontend/src/product/route-registry.ts` + `App.tsx` rota tablosunun gerçek çözümlemesinden üretildi (vitest, `route-registry.test.ts` aynı tabloyu her rota için araçsız, `/<gemi>` ve `?vessel=<gemi>` biçimiyle doğrular).

- **AÇILIYOR:** rota kendi ekranını açar (araç gerektiren ekranlar araçsız açılınca araç seçici gösterir).
- **ALIAS:** rota, işlevini sağlayan mevcut ekrana yönlenir (replaceState). FULL = işlevsel karşılık; PARTIAL = kısmi karşılık, eksik kısmı `.runtime/po-uat-20261205/missing-screens.md`te; ad değişikliği / U-11 = belgelenmiş eşdeğer.
- **EKSİK:** işlevini sağlayan ekran yok; "Sayfa bulunamadı" gösterilir ve `missing-screens.md`de listelenir. Erişim hatası gösterilmez.

Bu rapor kabul kaydı değildir: ekranın açılması alanların analizle tam uyumunu kanıtlamaz (PO testi ölçer).

**Toplam 241: AÇILIYOR 217 · ALIAS 24 · EKSİK 0** (ALIAS içinde: ALIAS (ad değişikliği) 4, ALIAS (U-11) 5, ALIAS-PARTIAL 0, ALIAS-FULL 15)

REWARD-INCENTIVE (07.12.2026, `feature/reward-incentive-20261207`): `reward-and-incentive` kendi ekranını açar (RewardWorkspace; sunucu: `GET /api/v1/reward-incentive` ve 14 komut). Kalan ALIAS-PARTIAL yok.

HR-PARTIAL-SCREENS (07.12.2026, `feature/hr-partial-screens-20261207`): `position-definitions`, `training-plan`, `crew-qualification-review` ve `crew-hr-dashboard` kendi ekranlarını açar (HrTalentWorkspace; sunucu: `/api/v1/hr/position-definitions`, `/training-plan`, `/qualification-reviews`, `/dashboard`). `employment-history` tam karşılık oldu: kişi kartı tüm istihdamları dönem ve durumla, istihdam kartı yerleşim, sözleşme, transfer, ayrılış planı ve durum geçmişini gösterir; kişi kimliğiyle açılınca o kişinin kartı açılır. Kalan tek ALIAS-PARTIAL `reward-and-incentive`.

CONFIG-REPORTS (dalga 10, `feature/config-reports-20261205`): 6 EKSİK (`system-lookups`, `dynamic-fields`, `report-builder`, `saved-reports`, `scheduled-reports`, `system-branding`) ve 3 ALIAS-PARTIAL (`permission-matrix`, `user-groups`, `users-mfa`) Yapılandırma rotası kendi ekranını açar (satırlardan yeniden sayıldı).

IDEAS-RISK (06.12.2026, `feature/ideas-risk-20261205`): öneri sisteminin beş ekranı, `risk-periodic-review`, `risk-register`, `risk-control-matrix` ve `action-plan` kendi ekranlarını açar; `near-miss-register`, `incident-register` (sunucu tarafı kategori grubu sekmesi), `unsafe-act` (UNSAFE_ACT ön seçimli yeni bildirim) ve `idea-recognition` (kabul edilen öneriden takdir adaylığı) tam karşılık oldu.

## Kanonik araç bağlamı (U-16)

Her ekranın okuyucusu biçimi belirler: komuta/rol panoları, mevzuat, römorkör/römorkaj, olaylar, veri güven, sistem ekranları `?vessel=<id>` okur; kayıt listesi ekranları (mürettebat, bakım, iş emri, PMS, teknik, emniyet işleri, günlükler, sertifika) `/<id>` okur. Diğer biçim her rota için kanonik biçime replaceState ile çevrilir; araç seçici (`vesselContextHref`) ve menü aynı biçimi üretir. Kapsamını sunucudan okuyan ekranlarda (`fixed`) adresteki araç düşürülür; kayıt kimliği taşıyan ekranlarda (`none`) adres değiştirilmez.

## U-11: başka ekrana giden yedi rota

| Rota | Karar |
|---|---|
| `crew-profile` | Detay ekranı: /app/crew-roster/{gemi}/crew-profile/{atama} (CrewWorkspace kişi kartı). Kimliksiz: araç seçici → mürettebat listesi. |
| `vessel-compliance-passport` | Detay ekranı: /app/fleet/{gemi}/passport (CompliancePassport). Kimliksiz: araç seçici → pasaport. |
| `work-order-detail` | Detay ekranı: /app/work-order-center/{gemi}?id={iş emri} (iş emri detayı ve yürütme paneli). Kayıtsız: iş emri listesi. |
| `technical-requisition` | Eşdeğer: /app/critical-spares/{gemi}?tab=requisitions — talepler sekmesi (teknik talep oluşturma ve izleme aynı ekranda). |
| `evidence-graph` | Eşdeğer (belgelenmiş karar, 58.02 CK-T16): kanıt grafiği mevzuat izlenebilirliği ekranında açılır; ikinci bir grafik yok. |
| `commercial-packages` | Eşdeğer (belgelenmiş): onaylı paket/fiyat yok; ölçülen değer sayfası eksik kataloğu adlandırır. Proje alanı. |
| `seven-minute-demo` | Eşdeğer (belgelenmiş): mevcut sentetik gemi demo yolculuğu (/app/ship-demo). Proje alanı. |

## Rota tablosu

| Rota | Modül | Kaynak | Durum | Araçsız açılış | `/{gemi}` ile açılış | Biçim |
|---|---|---|---|---|---|---|
| `command-center` | Bugün ve Komuta | 13.05 #14 Global Arama ve Komuta Merkezi | AÇILIYOR | `/app/command-center` (CommandDashboardWorkspace) | `/app/command-center?vessel={v}` (CommandDashboardWorkspace) | query |
| `poseidon-today` | Bugün ve Komuta | 13.05 #55 POSEIDON Bugün | ALIAS (ad değişikliği) | `/app/today` (ProductApp) | `/app/today/{v}` (ProductApp) | — |
| `production-home` | Bugün ve Komuta | 13.05 #68 Operasyonel Komuta Ana Sayfası | AÇILIYOR | `/app/production-home` (CommandDashboardWorkspace) | `/app/production-home?vessel={v}` (CommandDashboardWorkspace) | query |
| `command-bridge` | Bugün ve Komuta | 13.05 #126 Komuta Köprüsü | AÇILIYOR | `/app/command-bridge` (CommandDashboardWorkspace) | `/app/command-bridge?vessel={v}` (CommandDashboardWorkspace) | query |
| `executive-dashboard` | Bugün ve Komuta | 13.05 #4 Üst Yönetim Emniyet ve Filo Paneli | AÇILIYOR | `/app/executive-dashboard` (ExecutiveDashboardWorkspace) | `/app/executive-dashboard?vessel={v}` (ExecutiveDashboardWorkspace) | query |
| `fleet-dashboard` | Bugün ve Komuta | 13.05 #12 Filo Genel Bakış | AÇILIYOR | `/app/fleet-dashboard` (CommandDashboardWorkspace) | `/app/fleet-dashboard?vessel={v}` (CommandDashboardWorkspace) | query |
| `vessel-dashboard` | Bugün ve Komuta | 13.05 #13 Gemi Genel Bakış | AÇILIYOR | `/app/vessel-dashboard` (CommandDashboardWorkspace) | `/app/vessel-dashboard?vessel={v}` (CommandDashboardWorkspace) | query |
| `master-dashboard` | Bugün ve Komuta | 13.05 #5 Kaptan Komuta Paneli | AÇILIYOR | `/app/master-dashboard` (CommandDashboardWorkspace) | `/app/master-dashboard?vessel={v}` (CommandDashboardWorkspace) | query |
| `dpa-dashboard` | Bugün ve Komuta | 13.05 #6 DPA Emniyet Köprüsü Paneli | AÇILIYOR | `/app/dpa-dashboard` (CommandDashboardWorkspace) | `/app/dpa-dashboard?vessel={v}` (CommandDashboardWorkspace) | query |
| `chief-engineer-dashboard` | Bugün ve Komuta | 13.05 #7 Başmühendis Teknik Emniyet Paneli | AÇILIYOR | `/app/chief-engineer-dashboard` (CommandDashboardWorkspace) | `/app/chief-engineer-dashboard?vessel={v}` (CommandDashboardWorkspace) | query |
| `chief-officer-dashboard` | Bugün ve Komuta | 13.05 #8 Birinci Zabit Operasyon Paneli | AÇILIYOR | `/app/chief-officer-dashboard` (CommandDashboardWorkspace) | `/app/chief-officer-dashboard?vessel={v}` (CommandDashboardWorkspace) | query |
| `crew-dashboard` | Bugün ve Komuta | 13.05 #9 Mürettebat Bugün Paneli | AÇILIYOR | `/app/crew-dashboard` (CommandDashboardWorkspace) | `/app/crew-dashboard` (CommandDashboardWorkspace) | fixed |
| `auditor-dashboard` | Bugün ve Komuta | 13.05 #10 Denetçi Assurance Paneli | AÇILIYOR | `/app/auditor-dashboard` (CommandDashboardWorkspace) | `/app/auditor-dashboard?vessel={v}` (CommandDashboardWorkspace) | query |
| `admin-dashboard` | Bugün ve Komuta | 13.05 #11 Platform Yönetim Paneli | AÇILIYOR | `/app/admin-dashboard` (CommandDashboardWorkspace) | `/app/admin-dashboard` (CommandDashboardWorkspace) | fixed |
| `cyber-readiness-dashboard` | Bugün ve Komuta | 13.05 #20 Siber Hazırlık Paneli | AÇILIYOR | `/app/cyber-readiness-dashboard` (CommandDashboardWorkspace) | `/app/cyber-readiness-dashboard?vessel={v}` (CommandDashboardWorkspace) | query |
| `my-vessel` | Filo ve Varlıklar | 13.05 #56 Gemim / Teknem | AÇILIYOR | `/app/my-vessel` (CommandDashboardWorkspace) | `/app/my-vessel?vessel={v}` (CommandDashboardWorkspace) | query |
| `fleet-vessels` | Filo ve Varlıklar | 13.05 #85 Filo ve Gemiler/Römorkörler | ALIAS (ad değişikliği) | `/app/fleet` (ProductApp) | `/app/fleet/{v}` (ProductApp) | — |
| `special-ship-profile` | Filo ve Varlıklar | 13.05 #38 Özel Gemi / Kod Profilleri | AÇILIYOR | `/app/special-ship-profile` (CommandDashboardWorkspace) | `/app/special-ship-profile?vessel={v}` (CommandDashboardWorkspace) | query |
| `vessel-type-hub` | Filo ve Varlıklar | 13.05 #77 Gemi Tipi Merkezi | AÇILIYOR | `/app/vessel-type-hub` (CommandDashboardWorkspace) | `/app/vessel-type-hub?vessel={v}` (CommandDashboardWorkspace) | query |
| `tanker-workspace` | Filo ve Varlıklar | 13.05 #78 Tanker Operasyon Alanı | AÇILIYOR | `/app/tanker-workspace` (CommandDashboardWorkspace) | `/app/tanker-workspace?vessel={v}` (CommandDashboardWorkspace) | query |
| `oil-tanker-workspace` | Filo ve Varlıklar | 13.05 #79 Petrol / Ürün Tankeri Operasyon Alanı | AÇILIYOR | `/app/oil-tanker-workspace` (CommandDashboardWorkspace) | `/app/oil-tanker-workspace?vessel={v}` (CommandDashboardWorkspace) | query |
| `chemical-tanker-workspace` | Filo ve Varlıklar | 13.05 #80 Kimyasal Tanker Operasyon Alanı | AÇILIYOR | `/app/chemical-tanker-workspace` (CommandDashboardWorkspace) | `/app/chemical-tanker-workspace?vessel={v}` (CommandDashboardWorkspace) | query |
| `gas-tanker-workspace` | Filo ve Varlıklar | 13.05 #81 Sıvılaştırılmış Gaz Tankeri Operasyon Alanı | AÇILIYOR | `/app/gas-tanker-workspace` (CommandDashboardWorkspace) | `/app/gas-tanker-workspace?vessel={v}` (CommandDashboardWorkspace) | query |
| `bulk-workspace` | Filo ve Varlıklar | 13.05 #82 Dökme Yük Gemisi Operasyon Alanı | AÇILIYOR | `/app/bulk-workspace` (CommandDashboardWorkspace) | `/app/bulk-workspace?vessel={v}` (CommandDashboardWorkspace) | query |
| `container-workspace` | Filo ve Varlıklar | 13.05 #83 Konteyner Gemisi Operasyon Alanı | AÇILIYOR | `/app/container-workspace` (CommandDashboardWorkspace) | `/app/container-workspace?vessel={v}` (CommandDashboardWorkspace) | query |
| `tug-workspace` | Filo ve Varlıklar | 13.05 #84 Römorkör Operasyon Alanı | AÇILIYOR | `/app/tug-workspace` (CommandDashboardWorkspace) | `/app/tug-workspace?vessel={v}` (CommandDashboardWorkspace) | query |
| `operations-workspace` | Operasyonlar | 13.05 #57 Operasyonlar Çalışma Alanı | AÇILIYOR | `/app/operations-workspace` (CommandDashboardWorkspace) | `/app/operations-workspace?vessel={v}` (CommandDashboardWorkspace) | query |
| `colreg-navigation` | Operasyonlar | 13.05 #72 COLREG Seyir Kontrolü | AÇILIYOR | `/app/colreg-navigation` (CommandDashboardWorkspace) | `/app/colreg-navigation?vessel={v}` (CommandDashboardWorkspace) | query |
| `ship-operations` | Operasyonlar | 13.05 #89 Gemi Operasyonları | AÇILIYOR | `/app/ship-operations` (CommandDashboardWorkspace) | `/app/ship-operations?vessel={v}` (CommandDashboardWorkspace) | query |
| `environmental-ops` | Operasyonlar | 13.05 #115 Çevresel Operasyonlar | AÇILIYOR | `/app/environmental-ops` (CommandDashboardWorkspace) | `/app/environmental-ops?vessel={v}` (CommandDashboardWorkspace) | query |
| `departure-readiness` | Operasyonlar | 13.05 #127 Kalkış Hazırlık Kapısı | ALIAS (ad değişikliği) | `/app/departure-signoff` (DepartureReadinessWorkspace) | `/app/departure-signoff/{v}` (DepartureReadinessWorkspace) | — |
| `departure-signoff` | Operasyonlar | 13.05 #128 Kalkış Gözden Geçirme ve Onayı | AÇILIYOR | `/app/departure-signoff` (DepartureReadinessWorkspace) | `/app/departure-signoff/{v}` (DepartureReadinessWorkspace) | path |
| `voyage-live` | Operasyonlar | 13.05 #129 Canlı Sefer Merkezi | AÇILIYOR | `/app/voyage-live` (CommandDashboardWorkspace) | `/app/voyage-live?vessel={v}` (CommandDashboardWorkspace) | query |
| `watch-handover` | Operasyonlar | 13.05 #130 Vardiya Devir Teslimi | AÇILIYOR | `/app/watch-handover` (CommandDashboardWorkspace) | `/app/watch-handover?vessel={v}` (CommandDashboardWorkspace) | query |
| `arrival-readiness` | Operasyonlar | 13.05 #131 Varış Hazırlık Kapısı | AÇILIYOR | `/app/arrival-readiness` (CommandDashboardWorkspace) | `/app/arrival-readiness?vessel={v}` (CommandDashboardWorkspace) | query |
| `noon-report` | Operasyonlar | 13.05 #186 Öğle Raporu ve Günlük Pozisyon | AÇILIYOR | `/app/noon-report` (DailyReportWorkspace) | `/app/noon-report/{v}` (DailyReportWorkspace) | path |
| `deck-daily-log` | Operasyonlar | 13.05 #187 Güverte Günlük Kayıt Defteri | AÇILIYOR | `/app/deck-daily-log` (DailyReportWorkspace) | `/app/deck-daily-log/{v}` (DailyReportWorkspace) | path |
| `engine-daily-log` | Operasyonlar | 13.05 #188 Makine Günlük Kayıt Defteri | AÇILIYOR | `/app/engine-daily-log` (DailyReportWorkspace) | `/app/engine-daily-log/{v}` (DailyReportWorkspace) | path |
| `fuel-bunker-log` | Operasyonlar | 13.05 #189 Yakıt, Bunker ve ROB Kaydı | AÇILIYOR | `/app/fuel-bunker-log` (ShipOperationsWorkspace) | `/app/fuel-bunker-log/{v}` (ShipOperationsWorkspace) | path |
| `port-activity-sof` | Operasyonlar | 13.05 #190 Liman Aktivitesi ve Statement of Facts | AÇILIYOR | `/app/port-activity-sof` (ShipOperationsWorkspace) | `/app/port-activity-sof/{v}` (ShipOperationsWorkspace) | path |
| `operational-downtime` | Operasyonlar | 13.05 #191 Operasyonel Duruş ve Loss of Hire | AÇILIYOR | `/app/operational-downtime` (DowntimeWorkspace) | `/app/operational-downtime/{v}` (DowntimeWorkspace) | path |
| `tug-command` | Operasyonlar | 13.05 #173 Römorkör Komuta Merkezi | AÇILIYOR | `/app/tug-command` (TugWorkspace) | `/app/tug-command?vessel={v}` (TugWorkspace) | query |
| `tug-job-intake` | Operasyonlar | 13.05 #174 Römorkör İş Talebi | AÇILIYOR | `/app/tug-job-intake` (TugWorkspace) | `/app/tug-job-intake?vessel={v}` (TugWorkspace) | query |
| `tug-job-board` | Operasyonlar | 13.05 #175 Römorkör İş Panosu | AÇILIYOR | `/app/tug-job-board` (TugWorkspace) | `/app/tug-job-board?vessel={v}` (TugWorkspace) | query |
| `tug-job-detail` | Operasyonlar | 13.05 #176 Römorkör İş Detayı | AÇILIYOR (iş seçilmeden iş panosu, U-26) | `/app/tug-job-board` (TugWorkspace) | `/app/tug-job-detail/{v}` (TugWorkspace) | none |
| `tug-assignment` | Operasyonlar | 13.05 #177 Römorkör Atama ve Çakışma Kontrolü | AÇILIYOR | `/app/tug-assignment` (TugReadinessWorkspace) | `/app/tug-assignment?vessel={v}` (TugReadinessWorkspace) | query |
| `tug-readiness` | Operasyonlar | 13.05 #178 Römorkör Operasyon Hazırlığı | AÇILIYOR | `/app/tug-readiness` (TugReadinessWorkspace) | `/app/tug-readiness?vessel={v}` (TugReadinessWorkspace) | query |
| `towage-plan` | Operasyonlar | 13.05 #179 Römorkaj / Çekme Operasyon Planı | AÇILIYOR | `/app/towage-plan` (TowageWorkspace) | `/app/towage-plan?vessel={v}` (TowageWorkspace) | query |
| `towage-risk-briefing` | Operasyonlar | 13.05 #180 Römorkaj Risk ve Brifing | AÇILIYOR | `/app/towage-risk-briefing` (TowageWorkspace) | `/app/towage-risk-briefing?vessel={v}` (TowageWorkspace) | query |
| `towage-execution` | Operasyonlar | 13.05 #181 Römorkaj Operasyon Yürütme | AÇILIYOR | `/app/towage-execution` (FieldOpsWorkspace) | `/app/towage-execution?vessel={v}` (FieldOpsWorkspace) | query |
| `tug-equipment-readiness` | Operasyonlar | 13.05 #182 Römorkör Ekipman Hazırlığı | AÇILIYOR | `/app/tug-equipment-readiness` (TugReadinessWorkspace) | `/app/tug-equipment-readiness?vessel={v}` (TugReadinessWorkspace) | query |
| `tug-crew-readiness` | Operasyonlar | 13.05 #183 Römorkör Mürettebat Hazırlığı | AÇILIYOR | `/app/tug-crew-readiness` (TugReadinessWorkspace) | `/app/tug-crew-readiness?vessel={v}` (TugReadinessWorkspace) | query |
| `tug-daily-log` | Operasyonlar | 13.05 #184 Römorkör Günlük Operasyon Defteri | AÇILIYOR | `/app/tug-daily-log` (FieldOpsWorkspace) | `/app/tug-daily-log?vessel={v}` (FieldOpsWorkspace) | query |
| `tug-operation-history` | Operasyonlar | 13.05 #185 Römorkör Operasyon Geçmişi | AÇILIYOR | `/app/tug-operation-history` (TugOperationsWorkspace) | `/app/tug-operation-history?vessel={v}` (TugOperationsWorkspace) | query |
| `people-workspace` | Mürettebat ve Yetkinlik | 13.05 #58 Mürettebat ve İnsanlar Çalışma Alanı | AÇILIYOR | `/app/people-workspace` (PeopleWorkspace) | `/app/people-workspace/{v}` (PeopleWorkspace) | none |
| `crew-roster` | Mürettebat ve Yetkinlik | 13.05 #152 Mürettebat Listesi | AÇILIYOR | araç seçici | `/app/crew-roster/{v}` (CrewWorkspace) | path |
| `crew-profile` | Mürettebat ve Yetkinlik | 13.05 #153 Mürettebat Kişi Kartı | AÇILIYOR | araç seçici | `/app/crew-roster/{v}` (CrewWorkspace) | — |
| `crew-assignments` | Mürettebat ve Yetkinlik | 13.05 #154 Mürettebat Atama ve Giriş/Çıkış | AÇILIYOR | `/app/crew-assignments` (CrewAssignmentsWorkspace) | `/app/crew-assignments/{v}` (CrewAssignmentsWorkspace) | none |
| `crew-certificates` | Mürettebat ve Yetkinlik | 13.05 #155 Mürettebat Sertifika ve Onayları | AÇILIYOR | araç seçici | `/app/crew-certificates/{v}` (CrewComplianceWorkspace) | path |
| `crew-rotation-planner` | Mürettebat ve Yetkinlik | 13.05 #157 Mürettebat Rotasyon Planlayıcısı | AÇILIYOR | `/app/crew-rotation-planner` (CrewPlanningWorkspace) | `/app/crew-rotation-planner/{v}` (CrewPlanningWorkspace) | path |
| `competency-pool` | Mürettebat ve Yetkinlik | 13.05 #90 Personel Yetkinlik Havuzu | AÇILIYOR | `/app/competency-pool` (CrewPlanningWorkspace) | `/app/competency-pool/{v}` (CrewPlanningWorkspace) | none |
| `competency-management` | Mürettebat ve Yetkinlik | 13.05 #91 Yetkinlik Yönetimi | AÇILIYOR | `/app/competency-management` (CrewPlanningWorkspace) | `/app/competency-management/{v}` (CrewPlanningWorkspace) | path |
| `crew-competence` | Mürettebat ve Yetkinlik | 13.05 #92 Mürettebat ve Yetkinlik | AÇILIYOR | `/app/crew-competence` (CrewPlanningWorkspace) | `/app/crew-competence/{v}` (CrewPlanningWorkspace) | path |
| `training-position-matrix` | Mürettebat ve Yetkinlik | 13.05 #156 Eğitim – Pozisyon Matrisi | AÇILIYOR | araç seçici | `/app/training-position-matrix/{v}` (CrewComplianceWorkspace) | path |
| `ocimf-crew-matrix` | Mürettebat ve Yetkinlik | 13.05 #158 OCIMF Mürettebat Matrisi | AÇILIYOR | `/app/ocimf-crew-matrix` (CrewPlanningWorkspace) | `/app/ocimf-crew-matrix/{v}` (CrewPlanningWorkspace) | path |
| `fatigue-intelligence` | Mürettebat ve Yetkinlik | 13.05 #21 Yorgunluk ve Çalışma/Dinlenme Zekâsı | AÇILIYOR | `/app/fatigue-intelligence` (CrewPlanningWorkspace) | `/app/fatigue-intelligence/{v}` (CrewPlanningWorkspace) | path |
| `emergency-role-readiness` | Mürettebat ve Yetkinlik | 13.05 #23 Acil Durum Rol Hazırlığı | AÇILIYOR | `/app/emergency-role-readiness` (CrewPlanningWorkspace) | `/app/emergency-role-readiness/{v}` (CrewPlanningWorkspace) | path |
| `crew-eligibility` | Mürettebat ve Yetkinlik | 13.05 #111 Mürettebat Göreve Uygunluk Motoru | AÇILIYOR | `/app/crew-eligibility` (CrewPlanningWorkspace) | `/app/crew-eligibility/{v}` (CrewPlanningWorkspace) | path |
| `safe-manning` | Mürettebat ve Yetkinlik | 13.05 #112 Asgari Emniyetli Donatım ve Atama Kapısı | AÇILIYOR | araç seçici | `/app/safe-manning/{v}` (CrewComplianceWorkspace) | path |
| `watchkeeping` | Mürettebat ve Yetkinlik | 13.05 #113 Vardiya ve Dinlenme Yönetimi | AÇILIYOR | `/app/watchkeeping` (CrewPlanningWorkspace) | `/app/watchkeeping/{v}` (CrewPlanningWorkspace) | path |
| `technical-workspace` | Teknik ve PMS | 13.05 #59 Teknik Hazırlık | AÇILIYOR | `/app/technical-workspace` (TechnicalScreensWorkspace) | `/app/technical-workspace/{v}` (TechnicalScreensWorkspace) | path |
| `asset-reliability` | Teknik ve PMS | 13.05 #95 Varlık Güvenilirliği | AÇILIYOR | `/app/asset-reliability` (TechnicalScreensWorkspace) | `/app/asset-reliability/{v}` (TechnicalScreensWorkspace) | path |
| `pms-command-center` | Teknik ve PMS | 13.05 #138 PMS Komuta Merkezi | AÇILIYOR | `/app/pms-command-center` (PmsCommandCenterWorkspace) | `/app/pms-command-center/{v}` (PmsCommandCenterWorkspace) | path |
| `equipment-hierarchy` | Teknik ve PMS | 13.05 #139 Ekipman Hiyerarşisi | AÇILIYOR | araç seçici | `/app/equipment-hierarchy/{v}` (TechnicalWorkspace) | path |
| `equipment-component-profile` | Teknik ve PMS | 13.05 #140 Ekipman ve Bileşen Kartı | AÇILIYOR | `/app/equipment-component-profile` (TechnicalScreensWorkspace) | `/app/equipment-component-profile/{v}` (TechnicalScreensWorkspace) | path |
| `job-pool` | Teknik ve PMS | 13.05 #141 Bakım İş Havuzu | AÇILIYOR | `/app/job-pool` (TechnicalScreensWorkspace) | `/app/job-pool/{v}` (TechnicalScreensWorkspace) | path |
| `maintenance-plan` | Teknik ve PMS | 13.05 #142 Bakım Planı | AÇILIYOR | araç seçici | `/app/maintenance-plan/{v}` (TechnicalWorkspace) | path |
| `work-order-center` | Teknik ve PMS | 13.05 #143 İş Emri Merkezi | AÇILIYOR | `/app/work-order-center` (WorkOrderWorkspace) | `/app/work-order-center/{v}` (WorkOrderWorkspace) | path |
| `work-order-detail` | Teknik ve PMS | 13.05 #144 İş Emri Detayı ve Yürütme | ALIAS (U-11) | `/app/work-order-center` (WorkOrderWorkspace) | `/app/work-order-center/{v}` (WorkOrderWorkspace) | — |
| `running-hours-meter` | Teknik ve PMS | 13.05 #145 Çalışma Saati ve Sayaç Kayıtları | AÇILIYOR | `/app/running-hours-meter` (TechnicalScreensWorkspace) | `/app/running-hours-meter/{v}` (TechnicalScreensWorkspace) | path |
| `condition-monitoring` | Teknik ve PMS | 13.05 #146 Durum İzleme | AÇILIYOR | `/app/condition-monitoring` (TechnicalScreensWorkspace) | `/app/condition-monitoring/{v}` (TechnicalScreensWorkspace) | path |
| `maintenance-history` | Teknik ve PMS | 13.05 #149 Bakım Geçmişi | AÇILIYOR | `/app/maintenance-history` (TechnicalScreensWorkspace) | `/app/maintenance-history/{v}` (TechnicalScreensWorkspace) | path |
| `drydock-planning` | Teknik ve PMS | 13.05 #150 Kuru Havuz Planlaması | AÇILIYOR | `/app/drydock-planning` (FieldOpsWorkspace) | `/app/drydock-planning?vessel={v}` (FieldOpsWorkspace) | query |
| `reliability-analytics` | Teknik ve PMS | 13.05 #151 Güvenilirlik Analitiği | AÇILIYOR | `/app/reliability-analytics` (TechnicalScreensWorkspace) | `/app/reliability-analytics/{v}` (TechnicalScreensWorkspace) | path |
| `service-engineer-report` | Teknik ve PMS | 13.05 #192 Servis ve Mühendis Raporu | AÇILIYOR | `/app/service-engineer-report` (ServiceReportWorkspace) | `/app/service-engineer-report/{v}` (ServiceReportWorkspace) | path |
| `spare-parts-catalog` | Teknik ve PMS | 13.05 #147 Yedek Parça Kataloğu | AÇILIYOR | `/app/spare-parts-catalog` (TechnicalScreensWorkspace) | `/app/spare-parts-catalog/{v}` (TechnicalScreensWorkspace) | path |
| `critical-spares` | Teknik ve PMS | 13.05 #148 Kritik Yedek Parça Hazırlığı | AÇILIYOR | `/app/critical-spares` (CriticalSparesWorkspace) | `/app/critical-spares/{v}` (CriticalSparesWorkspace) | path |
| `technical-requisition` | Teknik ve PMS | 13.05 #170 Teknik Talep | ALIAS (U-11) | `/app/critical-spares?tab=requisitions` (CriticalSparesWorkspace) | `/app/critical-spares/{v}?tab=requisitions` (CriticalSparesWorkspace) | — |
| `inventory-stock` | Teknik ve PMS | 13.05 #171 Envanter ve Stok | AÇILIYOR | `/app/inventory-stock` (TechnicalScreensWorkspace) | `/app/inventory-stock/{v}` (TechnicalScreensWorkspace) | path |
| `supplier-order-tracking` | Teknik ve PMS | 13.05 #172 Tedarikçi / Sipariş Takibi | AÇILIYOR | `/app/supplier-order-tracking` (TechnicalScreensWorkspace) | `/app/supplier-order-tracking/{v}` (TechnicalScreensWorkspace) | path |
| `safety-inbox` | Emniyet, Risk ve Acil Durum | 13.05 #1 Emniyet Gelen Kutusu | AÇILIYOR | `/app/safety-inbox` (SafetyScreensWorkspace) | `/app/safety-inbox/{v}` (SafetyScreensWorkspace) | path |
| `safety-workspace` | Emniyet, Risk ve Acil Durum | 13.05 #60 Emniyet ve Acil Durum Çalışma Alanı | AÇILIYOR | `/app/safety-workspace` (SafetyScreensWorkspace) | `/app/safety-workspace/{v}` (SafetyScreensWorkspace) | path |
| `safety-command` | Emniyet, Risk ve Acil Durum | 13.05 #76 Emniyet Komuta Merkezi | AÇILIYOR | `/app/safety-command` (SafetyScreensWorkspace) | `/app/safety-command/{v}` (SafetyScreensWorkspace) | path |
| `dpa-bridge` | Emniyet, Risk ve Acil Durum | 13.05 #86 DPA Köprüsü | AÇILIYOR | `/app/dpa-bridge` (SafetyScreensWorkspace) | `/app/dpa-bridge/{v}` (SafetyScreensWorkspace) | path |
| `masters-command` | Emniyet, Risk ve Acil Durum | 13.05 #87 Kaptan Komuta Merkezi | AÇILIYOR | `/app/masters-command` (SafetyScreensWorkspace) | `/app/masters-command/{v}` (SafetyScreensWorkspace) | path |
| `my-safety-impact` | Emniyet, Risk ve Acil Durum | 13.05 #27 Benim Emniyet Etkim | AÇILIYOR | `/app/my-safety-impact` (SafetyScreensWorkspace) | `/app/my-safety-impact` (SafetyScreensWorkspace) | fixed |
| `recognition-review` | Emniyet, Risk ve Acil Durum | 13.05 #28 Takdir ve Tanıma Değerlendirmesi | AÇILIYOR | `/app/recognition-review` (RecognitionWorkspace) | `/app/recognition-review/{v}` (RecognitionWorkspace) | none |
| `safety-culture-pulse` | Emniyet, Risk ve Acil Durum | 13.05 #29 Emniyet Kültürü Nabzı | AÇILIYOR | `/app/safety-culture-pulse` (CommandDashboardWorkspace) | `/app/safety-culture-pulse` (CommandDashboardWorkspace) | fixed |
| `confidential-reporting` | Emniyet, Risk ve Acil Durum | 13.05 #30 Gizli / Anonim Bildirim | AÇILIYOR | `/app/confidential-reporting` (ConfidentialReportingWorkspace) | `/app/confidential-reporting?vessel={v}` (ConfidentialReportingWorkspace) | query |
| `events-learning` | Emniyet, Risk ve Acil Durum | 13.05 #94 Olaylar ve Öğrenme | ALIAS (ad değişikliği) | `/app/safety-events` (SafetyEventsWorkspace) | `/app/safety-events?vessel={v}` (SafetyEventsWorkspace) | — |
| `safety-intelligence` | Emniyet, Risk ve Acil Durum | 13.05 #99 POSEIDON Emniyet Zekâsı | AÇILIYOR | `/app/safety-intelligence` (SafetyScreensWorkspace) | `/app/safety-intelligence/{v}` (SafetyScreensWorkspace) | path |
| `management-of-change` | Emniyet, Risk ve Acil Durum | 13.05 #18 Değişiklik Yönetimi (MOC) | AÇILIYOR | `/app/management-of-change` (ManagementOfChangeWorkspace) | `/app/management-of-change/{v}` (ManagementOfChangeWorkspace) | path |
| `safety-barrier-health` | Emniyet, Risk ve Acil Durum | 13.05 #22 Emniyet Bariyer Sağlığı | AÇILIYOR | `/app/safety-barrier-health` (SafetyScreensWorkspace) | `/app/safety-barrier-health/{v}` (SafetyScreensWorkspace) | path |
| `control-effectiveness` | Emniyet, Risk ve Acil Durum | 13.05 #41 Kontrol Etkinliği Motoru | AÇILIYOR | `/app/control-effectiveness` (SafetyScreensWorkspace) | `/app/control-effectiveness/{v}` (SafetyScreensWorkspace) | path |
| `risk-assessment` | Emniyet, Risk ve Acil Durum | 13.05 #194 Risk Değerlendirme Çalışma Alanı | AÇILIYOR | `/app/risk-assessment` (RiskAssessmentWorkspace) | `/app/risk-assessment/{v}` (RiskAssessmentWorkspace) | path |
| `risk-template-library` | Emniyet, Risk ve Acil Durum | 13.05 #195 Risk Şablon Kütüphanesi | AÇILIYOR | `/app/risk-template-library` (RiskTemplateLibraryWorkspace) | `/app/risk-template-library` (RiskTemplateLibraryWorkspace) | fixed |
| `high-risk-work` | Emniyet, Risk ve Acil Durum | 13.05 #196 Filo Yüksek Riskli İşler | AÇILIYOR | `/app/high-risk-work` (HighRiskWorkWorkspace) | `/app/high-risk-work?vesselId={v}` (HighRiskWorkWorkspace) | query |
| `dangerous-goods-response` | Emniyet, Risk ve Acil Durum | 13.05 #36 Tehlikeli Yük Acil Durum Müdahalesi | AÇILIYOR | `/app/dangerous-goods-response` (CommandDashboardWorkspace) | `/app/dangerous-goods-response?vessel={v}` (CommandDashboardWorkspace) | query |
| `emergency-readiness` | Emniyet, Risk ve Acil Durum | 13.05 #93 Acil Durum Hazırlığı | AÇILIYOR | `/app/emergency-readiness` (SafetyScreensWorkspace) | `/app/emergency-readiness/{v}` (SafetyScreensWorkspace) | path |
| `fleet-control-tower` | Emniyet, Risk ve Acil Durum | 13.05 #132 Filo Kontrol Kulesi | AÇILIYOR | `/app/fleet-control-tower` (SafetyScreensWorkspace) | `/app/fleet-control-tower` (SafetyScreensWorkspace) | fixed |
| `fleet-risk-clusters` | Emniyet, Risk ve Acil Durum | 13.05 #133 Filo Risk Kümeleri | AÇILIYOR | `/app/fleet-risk-clusters` (SafetyScreensWorkspace) | `/app/fleet-risk-clusters` (SafetyScreensWorkspace) | fixed |
| `fleet-learning` | Emniyet, Risk ve Acil Durum | 13.05 #134 Filo Öğrenme Merkezi | AÇILIYOR | `/app/fleet-learning` (SafetyScreensWorkspace) | `/app/fleet-learning` (SafetyScreensWorkspace) | fixed |
| `safety-performance` | Emniyet, Risk ve Acil Durum | 13.05 #135 Emniyet Performans Zekâsı | AÇILIYOR | `/app/safety-performance` (SafetyScreensWorkspace) | `/app/safety-performance` (SafetyScreensWorkspace) | fixed |
| `safety-digital-twin` | Emniyet, Risk ve Acil Durum | 13.05 #125 Emniyet Dijital İkizi | AÇILIYOR | `/app/safety-digital-twin` (CommandDashboardWorkspace) | `/app/safety-digital-twin?vessel={v}` (CommandDashboardWorkspace) | query |
| `regulatory-coverage-matrix` | Uyum, Mevzuat ve Assurance | 13.05 #39 Mevzuat Kapsama Matrisi | AÇILIYOR | `/app/regulatory-coverage-matrix` (RegulatoryScreensWorkspace) | `/app/regulatory-coverage-matrix?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `compliance-workspace` | Uyum, Mevzuat ve Assurance | 13.05 #61 Uyum Çalışma Alanı | AÇILIYOR | `/app/compliance-workspace` (RegulatoryScreensWorkspace) | `/app/compliance-workspace?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `regulatory-library` | Uyum, Mevzuat ve Assurance | 13.05 #69 Uyum Merkezi | AÇILIYOR | `/app/regulatory-library` (RegulatoryScreensWorkspace) | `/app/regulatory-library?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `regulatory-control` | Uyum, Mevzuat ve Assurance | 13.05 #100 Mevzuat Kontrol Merkezi | AÇILIYOR | `/app/regulatory-control` (RegulatoryScreensWorkspace) | `/app/regulatory-control?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `regulatory-trace` | Uyum, Mevzuat ve Assurance | 13.05 #101 Mevzuat İzlenebilirliği | AÇILIYOR | `/app/regulatory-trace` (RegulatoryScreensWorkspace) | `/app/regulatory-trace?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `regulatory-schema` | Uyum, Mevzuat ve Assurance | 13.05 #107 Ortak Mevzuat Şeması | AÇILIYOR | `/app/regulatory-schema` (RegulatoryScreensWorkspace) | `/app/regulatory-schema?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `unified-regulatory` | Uyum, Mevzuat ve Assurance | 13.05 #123 Birleşik Mevzuat Kontrol Merkezi | AÇILIYOR | `/app/unified-regulatory` (RegulatoryScreensWorkspace) | `/app/unified-regulatory?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `why-engine` | Uyum, Mevzuat ve Assurance | 13.05 #2 Neden CONDITIONAL? – Açıklama Motoru | AÇILIYOR | `/app/why-engine` (RegulatoryScreensWorkspace) | `/app/why-engine?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `requirement-master` | Uyum, Mevzuat ve Assurance | 13.05 #31 Gereksinim Ana Kaydı | AÇILIYOR | `/app/requirement-master` (RegulatoryScreensWorkspace) | `/app/requirement-master?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `applicability-rule-builder` | Uyum, Mevzuat ve Assurance | 13.05 #32 Uygulanabilirlik Kural Tasarımcısı | AÇILIYOR | `/app/applicability-rule-builder` (RegulatoryScreensWorkspace) | `/app/applicability-rule-builder?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `operational-control-library` | Uyum, Mevzuat ve Assurance | 13.05 #33 Operasyonel Kontrol Kütüphanesi | AÇILIYOR | `/app/operational-control-library` (RegulatoryScreensWorkspace) | `/app/operational-control-library?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `verification-gates` | Uyum, Mevzuat ve Assurance | 13.05 #34 Doğrulama Kapıları | AÇILIYOR | `/app/verification-gates` (RegulatoryScreensWorkspace) | `/app/verification-gates?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `applicability` | Uyum, Mevzuat ve Assurance | 13.05 #102 Uygulanabilirlik Motoru | AÇILIYOR | `/app/applicability` (RegulatoryScreensWorkspace) | `/app/applicability?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `regulatory-source-governance` | Uyum, Mevzuat ve Assurance | 13.05 #35 Mevzuat Kaynak Yönetişimi | AÇILIYOR | `/app/regulatory-source-governance` (RegulatoryScreensWorkspace) | `/app/regulatory-source-governance?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `regulatory-change-radar` | Uyum, Mevzuat ve Assurance | 13.05 #43 Mevzuat Değişiklik Radarı | AÇILIYOR | `/app/regulatory-change-radar` (RegulatoryScreensWorkspace) | `/app/regulatory-change-radar?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `future-regulation-sandbox` | Uyum, Mevzuat ve Assurance | 13.05 #44 Gelecek Mevzuat Simülasyon Alanı | AÇILIYOR | `/app/future-regulation-sandbox` (RuleTrialWorkspace) | `/app/future-regulation-sandbox/{v}` (RuleTrialWorkspace) | path |
| `regulatory-ai-governance` | Uyum, Mevzuat ve Assurance | 13.05 #45 Mevzuat ve Emniyet Yapay Zekâ Sınırları | AÇILIYOR | `/app/regulatory-ai-governance` (CommandDashboardWorkspace) | `/app/regulatory-ai-governance?vessel={v}` (CommandDashboardWorkspace) | query |
| `regulatory-corpus` | Uyum, Mevzuat ve Assurance | 13.05 #47 Denizcilik Mevzuat Külliyatı | AÇILIYOR | `/app/regulatory-corpus` (RegulatoryScreensWorkspace) | `/app/regulatory-corpus?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `regulatory-change-register` | Uyum, Mevzuat ve Assurance | 13.05 #50 Mevzuat Versiyon ve Değişiklik Sicili | AÇILIYOR | `/app/regulatory-change-register` (RegulatoryScreensWorkspace) | `/app/regulatory-change-register?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `regulatory-impact` | Uyum, Mevzuat ve Assurance | 13.05 #51 Mevzuat Değişiklik Etkisi | AÇILIYOR | `/app/regulatory-impact` (RegulatoryScreensWorkspace) | `/app/regulatory-impact?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `regulatory-versioning` | Uyum, Mevzuat ve Assurance | 13.05 #105 Mevzuat Versiyonları ve Değişiklik Etkisi | AÇILIYOR | `/app/regulatory-versioning` (RegulatoryScreensWorkspace) | `/app/regulatory-versioning?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `ism-complete-map` | Uyum, Mevzuat ve Assurance | 13.05 #46 ISM Tam Ürün Haritası | AÇILIYOR | `/app/ism-complete-map` (RegulatoryScreensWorkspace) | `/app/ism-complete-map?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `ism-certification` | Uyum, Mevzuat ve Assurance | 13.05 #98 ISM Sertifikasyon Hazırlığı | AÇILIYOR | `/app/ism-certification` (CommandDashboardWorkspace) | `/app/ism-certification?vessel={v}` (CommandDashboardWorkspace) | query |
| `ism-requirements` | Uyum, Mevzuat ve Assurance | 13.05 #104 ISM Gereksinim Kütüphanesi | AÇILIYOR | `/app/ism-requirements` (RegulatoryScreensWorkspace) | `/app/ism-requirements?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `ism-atomic` | Uyum, Mevzuat ve Assurance | 13.05 #106 ISM Atomik Kontrolleri | AÇILIYOR | `/app/ism-atomic` (RegulatoryScreensWorkspace) | `/app/ism-atomic?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `isps-security` | Uyum, Mevzuat ve Assurance | 13.05 #70 ISPS Güvenlik Kontrolü | AÇILIYOR | `/app/isps-security` (CommandDashboardWorkspace) | `/app/isps-security?vessel={v}` (CommandDashboardWorkspace) | query |
| `bwm-compliance` | Uyum, Mevzuat ve Assurance | 13.05 #71 Balast Suyu Uyum Yönetimi | AÇILIYOR | `/app/bwm-compliance` (CommandDashboardWorkspace) | `/app/bwm-compliance?vessel={v}` (CommandDashboardWorkspace) | query |
| `loadline-control` | Uyum, Mevzuat ve Assurance | 13.05 #73 Yükleme Sınırı (Load Line) Kontrolü | AÇILIYOR | `/app/loadline-control` (CommandDashboardWorkspace) | `/app/loadline-control?vessel={v}` (CommandDashboardWorkspace) | query |
| `solas-control` | Uyum, Mevzuat ve Assurance | 13.05 #108 SOLAS Kontrol Kütüphanesi | AÇILIYOR | `/app/solas-control` (RegulatoryScreensWorkspace) | `/app/solas-control?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `solas-chapters` | Uyum, Mevzuat ve Assurance | 13.05 #109 SOLAS Bölüm Haritası | AÇILIYOR | `/app/solas-chapters` (RegulatoryScreensWorkspace) | `/app/solas-chapters?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `stcw-control` | Uyum, Mevzuat ve Assurance | 13.05 #110 STCW Kontrol Kütüphanesi | AÇILIYOR | `/app/stcw-control` (RegulatoryScreensWorkspace) | `/app/stcw-control?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `mlc-control` | Uyum, Mevzuat ve Assurance | 13.05 #117 MLC Kontrol Kütüphanesi | AÇILIYOR | `/app/mlc-control` (RegulatoryScreensWorkspace) | `/app/mlc-control?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `seafarer-welfare` | Uyum, Mevzuat ve Assurance | 13.05 #118 Gemiadamı Refahı ve MLC | AÇILIYOR | `/app/seafarer-welfare` (CommandDashboardWorkspace) | `/app/seafarer-welfare?vessel={v}` (CommandDashboardWorkspace) | query |
| `mlc-certification` | Uyum, Mevzuat ve Assurance | 13.05 #119 MLC Sertifikasyonu ve DMLC | AÇILIYOR | `/app/mlc-certification` (CommandDashboardWorkspace) | `/app/mlc-certification?vessel={v}` (CommandDashboardWorkspace) | query |
| `marpol-control` | Uyum, Mevzuat ve Assurance | 13.05 #114 MARPOL Kontrol Kütüphanesi | AÇILIYOR | `/app/marpol-control` (RegulatoryScreensWorkspace) | `/app/marpol-control?vessel={v}` (RegulatoryScreensWorkspace) | query |
| `environmental-records` | Uyum, Mevzuat ve Assurance | 13.05 #116 Çevresel Kayıtlar ve Kanıtlar | AÇILIYOR | `/app/environmental-records` (CommandDashboardWorkspace) | `/app/environmental-records?vessel={v}` (CommandDashboardWorkspace) | query |
| `bulk-cargo-readiness` | Uyum, Mevzuat ve Assurance | 13.05 #37 IMSBC / Tahıl Yükü Hazırlığı | AÇILIYOR | `/app/bulk-cargo-readiness` (CommandDashboardWorkspace) | `/app/bulk-cargo-readiness?vessel={v}` (CommandDashboardWorkspace) | query |
| `imdg-control` | Uyum, Mevzuat ve Assurance | 13.05 #74 Tehlikeli Yük Kontrolü | AÇILIYOR | `/app/imdg-control` (CommandDashboardWorkspace) | `/app/imdg-control?vessel={v}` (CommandDashboardWorkspace) | query |
| `cargo-applicability` | Uyum, Mevzuat ve Assurance | 13.05 #88 Yük Uygulanabilirlik Motoru | AÇILIYOR | `/app/cargo-applicability` (CommandDashboardWorkspace) | `/app/cargo-applicability?vessel={v}` (CommandDashboardWorkspace) | query |
| `cert-document-register` | Uyum, Mevzuat ve Assurance | 13.05 #48 Sertifika ve Zorunlu Doküman Sicili | AÇILIYOR | `/app/cert-document-register` (CommandDashboardWorkspace) | `/app/cert-document-register?vessel={v}` (CommandDashboardWorkspace) | query |
| `psc-readiness-2026` | Uyum, Mevzuat ve Assurance | 13.05 #49 PSC Hazırlığı | AÇILIYOR | `/app/psc-readiness-2026` (CommandDashboardWorkspace) | `/app/psc-readiness-2026?vessel={v}` (CommandDashboardWorkspace) | query |
| `statutory-readiness` | Uyum, Mevzuat ve Assurance | 13.05 #75 Yasal Sertifika ve PSC Hazırlığı | AÇILIYOR | `/app/statutory-readiness` (CommandDashboardWorkspace) | `/app/statutory-readiness?vessel={v}` (CommandDashboardWorkspace) | query |
| `certificate-command-center` | Uyum, Mevzuat ve Assurance | 13.05 #159 Sertifika Zekâ Merkezi | AÇILIYOR | `/app/certificate-command-center` (CertificateWorkspace) | `/app/certificate-command-center/{v}` (CertificateWorkspace) | path |
| `survey-planner` | Uyum, Mevzuat ve Assurance | 13.05 #160 Sörvey Planlayıcısı | AÇILIYOR | `/app/survey-planner` (SurveyWorkspace) | `/app/survey-planner` (SurveyWorkspace) | fixed |
| `renewal-workflow` | Uyum, Mevzuat ve Assurance | 13.05 #161 Sertifika Yenileme Akışı | AÇILIYOR | `/app/renewal-workflow` (CertificateWorkspace) | `/app/renewal-workflow/{v}` (CertificateWorkspace) | path |
| `pre-survey-checklist` | Uyum, Mevzuat ve Assurance | 13.05 #193 Sörvey Öncesi Kontrol Listesi | AÇILIYOR | `/app/pre-survey-checklist` (SurveyWorkspace) | `/app/pre-survey-checklist/{v}` (SurveyWorkspace) | path |
| `inspection-memory` | Uyum, Mevzuat ve Assurance | 13.05 #3 Denetim ve Vetting Hafızası | AÇILIYOR | `/app/inspection-memory` (CommandDashboardWorkspace) | `/app/inspection-memory?vessel={v}` (CommandDashboardWorkspace) | query |
| `vessel-compliance-passport` | Uyum, Mevzuat ve Assurance | 13.05 #40 Dijital Uyum Pasaportu | AÇILIYOR | araç seçici | `/app/fleet/{v}/passport` (ProductApp) | — |
| `audit-ready` | Uyum, Mevzuat ve Assurance | 13.05 #62 Denetime Hazır | AÇILIYOR | `/app/audit-ready` (AuditReadyWorkspace) | `/app/audit-ready/{v}` (AuditReadyWorkspace) | path |
| `industry-assurance` | Uyum, Mevzuat ve Assurance | 13.05 #63 SIRE / TMSA Hazırlığı | AÇILIYOR | `/app/industry-assurance` (IndustryAssuranceWorkspace) | `/app/industry-assurance?vessel={v}` (IndustryAssuranceWorkspace) | query |
| `assurance-review` | Uyum, Mevzuat ve Assurance | 13.05 #97 Assurance ve Gözden Geçirme | AÇILIYOR | `/app/assurance-review` (CommandDashboardWorkspace) | `/app/assurance-review?vessel={v}` (CommandDashboardWorkspace) | query |
| `auditor-mode` | Uyum, Mevzuat ve Assurance | 13.05 #124 Denetçi / Mevzuat Görünümü | AÇILIYOR | `/app/auditor-mode` (CommandDashboardWorkspace) | `/app/auditor-mode?vessel={v}` (CommandDashboardWorkspace) | query |
| `data-trust-center` | Doküman, Kanıt ve Bilgi | 13.05 #17 Veri Güven Merkezi | AÇILIYOR | `/app/data-trust-center` (DataTrustCenterWorkspace) | `/app/data-trust-center?vessel={v}` (DataTrustCenterWorkspace) | query |
| `evidence-quality` | Doküman, Kanıt ve Bilgi | 13.05 #42 Kanıt Kalite Değerlendirmesi | AÇILIYOR | `/app/evidence-quality` (CommandDashboardWorkspace) | `/app/evidence-quality?vessel={v}` (CommandDashboardWorkspace) | query |
| `controlled-knowledge` | Doküman, Kanıt ve Bilgi | 13.05 #96 Kontrollü Bilgi Yönetimi | AÇILIYOR | `/app/controlled-knowledge` (CommandDashboardWorkspace) | `/app/controlled-knowledge?vessel={v}` (CommandDashboardWorkspace) | query |
| `evidence-graph` | Doküman, Kanıt ve Bilgi | 13.05 #103 Kanıt Grafiği | ALIAS (U-11) | `/app/regulatory-trace` (RegulatoryScreensWorkspace) | `/app/regulatory-trace?vessel={v}` (RegulatoryScreensWorkspace) | — |
| `integration-hub` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #65 Entegrasyon Merkezi | AÇILIYOR | `/app/integration-hub` (CommandDashboardWorkspace) | `/app/integration-hub?vessel={v}` (CommandDashboardWorkspace) | query |
| `connector-catalog` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #162 Bağlayıcı Kataloğu | AÇILIYOR | `/app/connector-catalog` (IntegrationDefinitionWorkspace) | `/app/connector-catalog/{v}` (IntegrationDefinitionWorkspace) | none |
| `integration-mapping` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #163 Entegrasyon Eşleştirme ve Dönüşüm | AÇILIYOR | `/app/integration-mapping` (IntegrationDefinitionWorkspace) | `/app/integration-mapping/{v}` (IntegrationDefinitionWorkspace) | none |
| `integration-events` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #164 Entegrasyon Olay İzleme | AÇILIYOR | `/app/integration-events` (CommandDashboardWorkspace) | `/app/integration-events?vessel={v}` (CommandDashboardWorkspace) | query |
| `poseidon-copilot` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #165 POSEIDON Copilot | AÇILIYOR | `/app/poseidon-copilot` (CommandDashboardWorkspace) | `/app/poseidon-copilot?vessel={v}` (CommandDashboardWorkspace) | query |
| `decision-center` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #166 Karar Merkezi | AÇILIYOR | `/app/decision-center` (CommandDashboardWorkspace) | `/app/decision-center?vessel={v}` (CommandDashboardWorkspace) | query |
| `recommendation-inbox` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #167 Öneri Gelen Kutusu | AÇILIYOR | `/app/recommendation-inbox` (RecommendationInboxWorkspace) | `/app/recommendation-inbox/{v}` (RecommendationInboxWorkspace) | path |
| `offline-conflict-center` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #19 Çevrimdışı Senkronizasyon ve Çakışma Merkezi | AÇILIYOR | `/app/offline-conflict-center` (ConflictCenterWorkspace) | `/app/offline-conflict-center?vessel={v}` (ConflictCenterWorkspace) | query |
| `mobile-operations` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #64 Mobil / Çevrimdışı Operasyonlar | AÇILIYOR | `/app/mobile-operations` (CommandDashboardWorkspace) | `/app/mobile-operations` (CommandDashboardWorkspace) | fixed |
| `mobile-task-center` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #168 Mobil Görev Merkezi | AÇILIYOR | `/app/mobile-task-center` (CommandDashboardWorkspace) | `/app/mobile-task-center` (CommandDashboardWorkspace) | fixed |
| `qr-asset-scan` | Platform, Entegrasyon ve Yapay Zekâ | 13.05 #169 QR Varlık Tarama | AÇILIYOR | `/app/qr-asset-scan` (TechnicalScreensWorkspace) | `/app/qr-asset-scan/{v}` (TechnicalScreensWorkspace) | path |
| `management-governance` | Yönetim ve Analitik | 13.05 #136 Yönetim Yönetişimi | AÇILIYOR | `/app/management-governance` (ManagementReviewWorkspace) | `/app/management-governance/{v}` (ManagementReviewWorkspace) | none |
| `management-review` | Yönetim ve Analitik | 13.05 #137 Yönetimin Gözden Geçirmesi | AÇILIYOR | `/app/management-review` (ManagementReviewWorkspace) | `/app/management-review/{v}` (ManagementReviewWorkspace) | none |
| `customer-value` | Yönetim ve Analitik | 13.05 #52 Müşteri Başarısı ve Değer Takibi | AÇILIYOR | `/app/customer-value` (CommandDashboardWorkspace) | `/app/customer-value` (CommandDashboardWorkspace) | fixed |
| `pilot-mode` | Yönetim ve Analitik | 13.05 #54 30 Günlük Pilot Modu | AÇILIYOR | `/app/pilot-mode` (CommandDashboardWorkspace) | `/app/pilot-mode` (CommandDashboardWorkspace) | fixed |
| `commercial-packages` | Yönetim ve Analitik | 13.05 #66 Ticari Paketler | ALIAS (U-11) | `/app/customer-value` (CommandDashboardWorkspace) | `/app/customer-value` (CommandDashboardWorkspace) | — |
| `seven-minute-demo` | Yönetim ve Analitik | 13.05 #67 7 Dakikalık Alıcı Demosu | ALIAS (U-11) | `/app/ship-demo` (ShipDemoJourney) | `/app/ship-demo/{v}` (ShipDemoJourney) | — |
| `workflow-engine` | Sistem ve Ayarlar | 13.05 #15 İş Akışı ve Onay Motoru | AÇILIYOR | `/app/workflow-engine` (WorkflowWorkspace) | `/app/workflow-engine/{v}` (WorkflowWorkspace) | none |
| `notification-escalation` | Sistem ve Ayarlar | 13.05 #16 Bildirim ve Eskalasyon Motoru | AÇILIYOR | `/app/notification-escalation` (NotificationWorkspace) | `/app/notification-escalation?vessel={v}` (NotificationWorkspace) | query |
| `tenant-configuration` | Sistem ve Ayarlar | 13.05 #24 Şirket/Tenant Konfigürasyonu ve Kurulum | AÇILIYOR | `/app/tenant-configuration` (ParameterWorkspace) | `/app/tenant-configuration/{v}` (ParameterWorkspace) | none |
| `system-health` | Sistem ve Ayarlar | 13.05 #25 Sistem ve Entegrasyon Sağlığı | AÇILIYOR | `/app/system-health` (SystemHealthWorkspace) | `/app/system-health?vessel={v}` (SystemHealthWorkspace) | query |
| `production-readiness` | Sistem ve Ayarlar | 13.05 #26 Canlı Ortam Hazırlık Kapısı | AÇILIYOR | `/app/production-readiness` (CommandDashboardWorkspace) | `/app/production-readiness` (CommandDashboardWorkspace) | fixed |
| `excel-migration` | Sistem ve Ayarlar | 13.05 #53 Excel’den POSEIDON’a Veri Aktarım Sihirbazı | AÇILIYOR | araç seçici | `/app/excel-migration/{v}` (ImportWorkspace) | path |
| `cyber-control` | Sistem ve Ayarlar | 13.05 #120 Siber Emniyet Kontrol Kütüphanesi | AÇILIYOR | `/app/cyber-control` (CommandDashboardWorkspace) | `/app/cyber-control?vessel={v}` (CommandDashboardWorkspace) | query |
| `cyber-readiness` | Sistem ve Ayarlar | 13.05 #121 Siber Hazırlık | AÇILIYOR | `/app/cyber-readiness` (CommandDashboardWorkspace) | `/app/cyber-readiness?vessel={v}` (CommandDashboardWorkspace) | query |
| `cyber-incident` | Sistem ve Ayarlar | 13.05 #122 Siber Olay Müdahalesi | AÇILIYOR | `/app/cyber-incident` (CommandDashboardWorkspace) | `/app/cyber-incident?vessel={v}` (CommandDashboardWorkspace) | query |
| `ptw-center` | PTW | v6 kapsam matrisi (doc.txt U-01); 50.01 Rev3 N19-N39 | AÇILIYOR | `/app/ptw-center` (PermitToWorkWorkspace) | `/app/ptw-center?vessel={v}` (PermitToWorkWorkspace) | query |
| `ptw-application` | PTW | v6 kapsam matrisi (doc.txt U-01); 50.01 Rev3 N19-N39 | AÇILIYOR | `/app/ptw-application` (PermitToWorkWorkspace) | `/app/ptw-application?vessel={v}` (PermitToWorkWorkspace) | query |
| `ptw-hazard-controls` | PTW | v6 kapsam matrisi (doc.txt U-01); 50.01 Rev3 N19-N39 | AÇILIYOR | `/app/ptw-hazard-controls` (PermitToWorkWorkspace) | `/app/ptw-hazard-controls?vessel={v}` (PermitToWorkWorkspace) | query |
| `ptw-isolation` | PTW | v6 kapsam matrisi (doc.txt U-01); 50.01 Rev3 N19-N39 | AÇILIYOR | `/app/ptw-isolation` (PermitToWorkWorkspace) | `/app/ptw-isolation?vessel={v}` (PermitToWorkWorkspace) | query |
| `ptw-gas-check` | PTW | v6 kapsam matrisi (doc.txt U-01); 50.01 Rev3 N19-N39 | AÇILIYOR | `/app/ptw-gas-check` (PermitToWorkWorkspace) | `/app/ptw-gas-check?vessel={v}` (PermitToWorkWorkspace) | query |
| `ptw-approval` | PTW | v6 kapsam matrisi (doc.txt U-01); 50.01 Rev3 N19-N39 | AÇILIYOR | `/app/ptw-approval` (PermitToWorkWorkspace) | `/app/ptw-approval?vessel={v}` (PermitToWorkWorkspace) | query |
| `ptw-closeout` | PTW | v6 kapsam matrisi (doc.txt U-01); 50.01 Rev3 N19-N39 | AÇILIYOR | `/app/ptw-closeout` (PermitToWorkWorkspace) | `/app/ptw-closeout?vessel={v}` (PermitToWorkWorkspace) | query |
| `idea-inbox` | Öneri | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR | `/app/idea-inbox` (IdeasWorkspace) | `/app/idea-inbox` (IdeasWorkspace) | none |
| `idea-new` | Öneri | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR | `/app/idea-new` (IdeasWorkspace) | `/app/idea-new` (IdeasWorkspace) | none |
| `idea-evaluation` | Öneri | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR | `/app/idea-evaluation` (IdeasWorkspace) | `/app/idea-evaluation` (IdeasWorkspace) | none |
| `idea-benefit` | Öneri | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR | `/app/idea-benefit` (IdeasWorkspace) | `/app/idea-benefit` (IdeasWorkspace) | none |
| `idea-recognition` | Öneri | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/recognition-review[?idea=IDEA-…]` (RecognitionWorkspace) | `/app/recognition-review` (RecognitionWorkspace) | — |
| `idea-history` | Öneri | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR | `/app/idea-history` (IdeasWorkspace) | `/app/idea-history` (IdeasWorkspace) | none |
| `near-miss-register` | Olay ve ramak kala | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/safety-events?group=NEAR_MISS` (SafetyEventsWorkspace) | `/app/safety-events?vessel={v}&group=NEAR_MISS` (SafetyEventsWorkspace) | — |
| `near-miss-detail` | Olay ve ramak kala | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/safety-events` (SafetyEventsWorkspace) | `/app/safety-events?vessel={v}` (SafetyEventsWorkspace) | — |
| `incident-register` | Olay ve ramak kala | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/safety-events?group=INCIDENT` (SafetyEventsWorkspace) | `/app/safety-events?vessel={v}&group=INCIDENT` (SafetyEventsWorkspace) | — |
| `incident-investigation` | Olay ve ramak kala | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/safety-events` (SafetyEventsWorkspace) | `/app/safety-events?vessel={v}` (SafetyEventsWorkspace) | — |
| `safety-observation` | Olay ve ramak kala | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/safety-events` (SafetyEventsWorkspace) | `/app/safety-events?vessel={v}&new=1` (SafetyEventsWorkspace) | — |
| `unsafe-act` | Olay ve ramak kala | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/safety-events?group=UNSAFE` (SafetyEventsWorkspace) | `/app/safety-events?vessel={v}&new=1&category=UNSAFE_ACT` (SafetyEventsWorkspace) | — |
| `action-plan` | Olay ve ramak kala | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR | `/app/action-plan` (ActionRegisterWorkspace, araç seçimi) | `/app/action-plan?vessel={v}` (ActionRegisterWorkspace) | query |
| `risk-register` | Risk | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR | `/app/risk-register` (RiskReviewWorkspace) | `/app/risk-register` (RiskReviewWorkspace) | fixed |
| `risk-control-matrix` | Risk | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR | araç seçici → `/app/risk-control-matrix/{v}` | `/app/risk-control-matrix/{v}` (RiskReviewWorkspace) | path (zorunlu) |
| `risk-periodic-review` | Risk | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR | `/app/risk-periodic-review` (RiskReviewWorkspace) | `/app/risk-periodic-review` (RiskReviewWorkspace) | fixed |
| `dynamic-fields` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (dalga 10) | `/app/dynamic-fields` (TenantDefinitionsWorkspace) | `/app/dynamic-fields` (TenantDefinitionsWorkspace) | none |
| `parameter-registry` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/tenant-configuration` (ParameterWorkspace) | `/app/tenant-configuration` (ParameterWorkspace) | — |
| `system-lookups` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (dalga 10) | `/app/system-lookups` (TenantDefinitionsWorkspace) | `/app/system-lookups` (TenantDefinitionsWorkspace) | none |
| `workflow-designer` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/workflow-engine` (WorkflowWorkspace) | `/app/workflow-engine` (WorkflowWorkspace) | — |
| `workflow-versions` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/workflow-engine` (WorkflowWorkspace) | `/app/workflow-engine` (WorkflowWorkspace) | — |
| `report-builder` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (dalga 10) | `/app/report-builder` (ReportCenterWorkspace) | `/app/report-builder` (ReportCenterWorkspace) | none |
| `saved-reports` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (dalga 10) | `/app/saved-reports` (ReportCenterWorkspace) | `/app/saved-reports` (ReportCenterWorkspace) | none |
| `scheduled-reports` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (dalga 10) | `/app/scheduled-reports` (ReportCenterWorkspace) | `/app/scheduled-reports` (ReportCenterWorkspace) | none |
| `permission-matrix` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (dalga 10) | `/app/permission-matrix` (AccessMatrixWorkspace) | `/app/permission-matrix` (AccessMatrixWorkspace) | none |
| `user-groups` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (dalga 10) | `/app/user-groups` (AccessMatrixWorkspace) | `/app/user-groups` (AccessMatrixWorkspace) | none |
| `users-mfa` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (dalga 10) | `/app/users-mfa` (AccessMatrixWorkspace) | `/app/users-mfa` (AccessMatrixWorkspace) | none |
| `audit-log` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/audit` (ProductApp) | `/app/audit?vesselId={v}` (ProductApp) | — |
| `system-branding` | Yapılandırma | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (dalga 10) | `/app/system-branding` (BrandingWorkspace) | `/app/system-branding` (BrandingWorkspace) | none |
| `personnel-register` | İK | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/people-workspace` (PeopleWorkspace) | `/app/people-workspace` (PeopleWorkspace) | — |
| `position-definitions` | İK | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (07.12) | `/app/position-definitions` (HrTalentWorkspace) | `/app/position-definitions` (HrTalentWorkspace) | fixed |
| `employment-history` | İK | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/people-workspace[/{kişi}]` (PeopleWorkspace) | `/app/people-workspace` (PeopleWorkspace) | — |
| `onboard-offboard` | İK | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/crew-assignments` (CrewAssignmentsWorkspace) | `/app/crew-assignments?vesselId={v}` (CrewAssignmentsWorkspace) | — |
| `training-plan` | İK | v6 kapsam matrisi (doc.txt U-01); 53.01 paragraph:102 | AÇILIYOR (07.12) | `/app/training-plan` (HrTalentWorkspace) | `/app/training-plan?vessel={v}` (HrTalentWorkspace) | query |
| `crew-qualification-review` | İK | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (07.12) | `/app/crew-qualification-review` (HrTalentWorkspace) | `/app/crew-qualification-review` (HrTalentWorkspace) | none |
| `watch-rest-register` | İK | v6 kapsam matrisi (doc.txt U-01) | ALIAS-FULL | `/app/watchkeeping` (CrewPlanningWorkspace) | `/app/watchkeeping/{v}` (CrewPlanningWorkspace) | — |
| `reward-and-incentive` | İK | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR | `/app/reward-and-incentive` (RewardWorkspace) | `/app/reward-and-incentive` (RewardWorkspace) | — |
| `crew-hr-dashboard` | İK | v6 kapsam matrisi (doc.txt U-01) | AÇILIYOR (07.12) | `/app/crew-hr-dashboard` (HrTalentWorkspace) | `/app/crew-hr-dashboard` (HrTalentWorkspace) | fixed |
