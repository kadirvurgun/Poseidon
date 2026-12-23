# 196 ekran envanteri — 03.12.2026

Kaynak: 13.05 Modül ve Menü Ağacı, `sheet:Modül Ağacı - 196 Ekran`. Karşılaştırma: `frontend/src/App.tsx` rotaları ve ekran kodu (`bad5a171`).

- **VAR:** ekran açılıyor (kendi adıyla veya belirtilen ekranda). Alanların analizle birebir tamlığı bu listede doğrulanmadı; PO testi bunu ölçer.
- **KISMİ:** işlevin bir bölümü belirtilen ekranda var, analizdeki ekran yok. Bu eşleme kod okumasına dayanan değerlendirmedir.
- **YOK:** kullanıcı ekranı yok (altyapısı olabilir).

Bu envanter kabul kaydı değildir; pilot iş listesi sayımını (114/121 iş, 932/970 SP) değiştirmez.

**Toplam 196: VAR 55 · KISMİ 22 · YOK 119**

| Ana menü | Toplam | Var | Kısmi | Yok |
|---|---|---|---|---|
| Bugün ve Komuta | 15 | 1 | 1 | 13 |
| Filo ve Varlıklar | 11 | 1 | 2 | 8 |
| Operasyonlar | 28 | 21 | 0 | 7 |
| Mürettebat ve Yetkinlik | 16 | 6 | 2 | 8 |
| Teknik ve PMS | 20 | 9 | 3 | 8 |
| Emniyet, Risk ve Acil Durum | 24 | 5 | 0 | 19 |
| Uyum, Mevzuat ve Assurance | 52 | 7 | 8 | 37 |
| Doküman, Kanıt ve Bilgi | 4 | 1 | 2 | 1 |
| Platform, Entegrasyon ve Yapay Zekâ | 11 | 1 | 1 | 9 |
| Yönetim ve Analitik | 6 | 0 | 2 | 4 |
| Sistem ve Ayarlar | 9 | 3 | 1 | 5 |

## Bugün ve Komuta

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 14 | Global Arama ve Komuta Merkezi | `command-center` | KISMİ | Çalışma alanı araması |
| 55 | POSEIDON Bugün | `poseidon-today` | VAR | Bugün |
| 68 | Operasyonel Komuta Ana Sayfası | `production-home` | YOK |  |
| 126 | Komuta Köprüsü | `command-bridge` | YOK |  |
| 4 | Üst Yönetim Emniyet ve Filo Paneli | `executive-dashboard` | YOK |  |
| 12 | Filo Genel Bakış | `fleet-dashboard` | YOK |  |
| 13 | Gemi Genel Bakış | `vessel-dashboard` | YOK |  |
| 5 | Kaptan Komuta Paneli | `master-dashboard` | YOK |  |
| 6 | DPA Emniyet Köprüsü Paneli | `dpa-dashboard` | YOK |  |
| 7 | Başmühendis Teknik Emniyet Paneli | `chief-engineer-dashboard` | YOK |  |
| 8 | Birinci Zabit Operasyon Paneli | `chief-officer-dashboard` | YOK |  |
| 9 | Mürettebat Bugün Paneli | `crew-dashboard` | YOK |  |
| 10 | Denetçi Assurance Paneli | `auditor-dashboard` | YOK |  |
| 11 | Platform Yönetim Paneli | `admin-dashboard` | YOK |  |
| 20 | Siber Hazırlık Paneli | `cyber-readiness-dashboard` | YOK |  |

## Filo ve Varlıklar

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 56 | Gemim / Teknem | `my-vessel` | KISMİ | Filo > araç ayrıntısı |
| 85 | Filo ve Gemiler/Römorkörler | `fleet-vessels` | VAR | Filo |
| 38 | Özel Gemi / Kod Profilleri | `special-ship-profile` | YOK |  |
| 77 | Gemi Tipi Merkezi | `vessel-type-hub` | YOK |  |
| 78 | Tanker Operasyon Alanı | `tanker-workspace` | YOK |  |
| 79 | Petrol / Ürün Tankeri Operasyon Alanı | `oil-tanker-workspace` | YOK |  |
| 80 | Kimyasal Tanker Operasyon Alanı | `chemical-tanker-workspace` | YOK |  |
| 81 | Sıvılaştırılmış Gaz Tankeri Operasyon Alanı | `gas-tanker-workspace` | YOK |  |
| 82 | Dökme Yük Gemisi Operasyon Alanı | `bulk-workspace` | YOK |  |
| 83 | Konteyner Gemisi Operasyon Alanı | `container-workspace` | YOK |  |
| 84 | Römorkör Operasyon Alanı | `tug-workspace` | KISMİ | Römorkör operasyonları |

## Operasyonlar

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 57 | Operasyonlar Çalışma Alanı | `operations-workspace` | YOK |  |
| 72 | COLREG Seyir Kontrolü | `colreg-navigation` | YOK |  |
| 89 | Gemi Operasyonları | `ship-operations` | YOK |  |
| 115 | Çevresel Operasyonlar | `environmental-ops` | YOK |  |
| 127 | Kalkış Hazırlık Kapısı | `departure-readiness` | VAR | Kalkış hazırlığı ve Kaptan kararı |
| 128 | Kalkış Gözden Geçirme ve Onayı | `departure-signoff` | VAR | kendi ekranı |
| 129 | Canlı Sefer Merkezi | `voyage-live` | YOK |  |
| 130 | Vardiya Devir Teslimi | `watch-handover` | YOK |  |
| 131 | Varış Hazırlık Kapısı | `arrival-readiness` | YOK |  |
| 186 | Öğle Raporu ve Günlük Pozisyon | `noon-report` | VAR | kendi ekranı |
| 187 | Güverte Günlük Kayıt Defteri | `deck-daily-log` | VAR | kendi ekranı |
| 188 | Makine Günlük Kayıt Defteri | `engine-daily-log` | VAR | kendi ekranı |
| 189 | Yakıt, Bunker ve ROB Kaydı | `fuel-bunker-log` | VAR | kendi ekranı |
| 190 | Liman Aktivitesi ve Statement of Facts | `port-activity-sof` | VAR | kendi ekranı |
| 191 | Operasyonel Duruş ve Loss of Hire | `operational-downtime` | VAR | kendi ekranı |
| 173 | Römorkör Komuta Merkezi | `tug-command` | VAR | kendi ekranı |
| 174 | Römorkör İş Talebi | `tug-job-intake` | VAR | kendi ekranı |
| 175 | Römorkör İş Panosu | `tug-job-board` | VAR | kendi ekranı |
| 176 | Römorkör İş Detayı | `tug-job-detail` | VAR | kendi ekranı |
| 177 | Römorkör Atama ve Çakışma Kontrolü | `tug-assignment` | VAR | kendi ekranı |
| 178 | Römorkör Operasyon Hazırlığı | `tug-readiness` | VAR | kendi ekranı |
| 179 | Römorkaj / Çekme Operasyon Planı | `towage-plan` | VAR | kendi ekranı |
| 180 | Römorkaj Risk ve Brifing | `towage-risk-briefing` | VAR | kendi ekranı |
| 181 | Römorkaj Operasyon Yürütme | `towage-execution` | VAR | kendi ekranı |
| 182 | Römorkör Ekipman Hazırlığı | `tug-equipment-readiness` | VAR | kendi ekranı |
| 183 | Römorkör Mürettebat Hazırlığı | `tug-crew-readiness` | VAR | kendi ekranı |
| 184 | Römorkör Günlük Operasyon Defteri | `tug-daily-log` | VAR | kendi ekranı |
| 185 | Römorkör Operasyon Geçmişi | `tug-operation-history` | VAR | kendi ekranı |

## Mürettebat ve Yetkinlik

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 58 | Mürettebat ve İnsanlar Çalışma Alanı | `people-workspace` | YOK |  |
| 152 | Mürettebat Listesi | `crew-roster` | VAR | kendi ekranı |
| 153 | Mürettebat Kişi Kartı | `crew-profile` | VAR | kendi ekranı |
| 154 | Mürettebat Atama ve Giriş/Çıkış | `crew-assignments` | KISMİ | Mürettebat listesi > atama geçmişi |
| 155 | Mürettebat Sertifika ve Onayları | `crew-certificates` | VAR | kendi ekranı |
| 157 | Mürettebat Rotasyon Planlayıcısı | `crew-rotation-planner` | YOK |  |
| 90 | Personel Yetkinlik Havuzu | `competency-pool` | YOK |  |
| 91 | Yetkinlik Yönetimi | `competency-management` | YOK |  |
| 92 | Mürettebat ve Yetkinlik | `crew-competence` | VAR | Eğitim-Pozisyon Matrisi |
| 156 | Eğitim – Pozisyon Matrisi | `training-position-matrix` | VAR | kendi ekranı |
| 158 | OCIMF Mürettebat Matrisi | `ocimf-crew-matrix` | YOK |  |
| 21 | Yorgunluk ve Çalışma/Dinlenme Zekâsı | `fatigue-intelligence` | YOK |  |
| 23 | Acil Durum Rol Hazırlığı | `emergency-role-readiness` | YOK |  |
| 111 | Mürettebat Göreve Uygunluk Motoru | `crew-eligibility` | KISMİ | Mürettebat/römorkör hazırlık kontrolleri |
| 112 | Asgari Emniyetli Donatım ve Atama Kapısı | `safe-manning` | VAR | kendi ekranı |
| 113 | Vardiya ve Dinlenme Yönetimi | `watchkeeping` | YOK |  |

## Teknik ve PMS

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 59 | Teknik Hazırlık | `technical-workspace` | YOK |  |
| 95 | Varlık Güvenilirliği | `asset-reliability` | YOK |  |
| 138 | PMS Komuta Merkezi | `pms-command-center` | VAR | kendi ekranı |
| 139 | Ekipman Hiyerarşisi | `equipment-hierarchy` | VAR | kendi ekranı |
| 140 | Ekipman ve Bileşen Kartı | `equipment-component-profile` | KISMİ | Ekipman hiyerarşisi > kayıt |
| 141 | Bakım İş Havuzu | `job-pool` | YOK |  |
| 142 | Bakım Planı | `maintenance-plan` | VAR | kendi ekranı |
| 143 | İş Emri Merkezi | `work-order-center` | VAR | kendi ekranı |
| 144 | İş Emri Detayı ve Yürütme | `work-order-detail` | VAR | İş emirleri |
| 145 | Çalışma Saati ve Sayaç Kayıtları | `running-hours-meter` | KISMİ | Bakım gözlemleri |
| 146 | Durum İzleme | `condition-monitoring` | YOK |  |
| 149 | Bakım Geçmişi | `maintenance-history` | YOK |  |
| 150 | Kuru Havuz Planlaması | `drydock-planning` | VAR | kendi ekranı |
| 151 | Güvenilirlik Analitiği | `reliability-analytics` | YOK |  |
| 192 | Servis ve Mühendis Raporu | `service-engineer-report` | VAR | kendi ekranı |
| 147 | Yedek Parça Kataloğu | `spare-parts-catalog` | KISMİ | Kritik yedekler |
| 148 | Kritik Yedek Parça Hazırlığı | `critical-spares` | VAR | kendi ekranı |
| 170 | Teknik Talep | `technical-requisition` | VAR | Kritik yedekler ve talepler |
| 171 | Envanter ve Stok | `inventory-stock` | YOK |  |
| 172 | Tedarikçi / Sipariş Takibi | `supplier-order-tracking` | YOK |  |

## Emniyet, Risk ve Acil Durum

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 1 | Emniyet Gelen Kutusu | `safety-inbox` | YOK |  |
| 60 | Emniyet ve Acil Durum Çalışma Alanı | `safety-workspace` | YOK |  |
| 76 | Emniyet Komuta Merkezi | `safety-command` | YOK |  |
| 86 | DPA Köprüsü | `dpa-bridge` | YOK |  |
| 87 | Kaptan Komuta Merkezi | `masters-command` | YOK |  |
| 27 | Benim Emniyet Etkim | `my-safety-impact` | YOK |  |
| 28 | Takdir ve Tanıma Değerlendirmesi | `recognition-review` | YOK |  |
| 29 | Emniyet Kültürü Nabzı | `safety-culture-pulse` | YOK |  |
| 30 | Gizli / Anonim Bildirim | `confidential-reporting` | VAR | Olaylar ve ramak kala > Gizli |
| 94 | Olaylar ve Öğrenme | `events-learning` | VAR | Olaylar ve ramak kala |
| 99 | POSEIDON Emniyet Zekâsı | `safety-intelligence` | YOK |  |
| 18 | Değişiklik Yönetimi (MOC) | `management-of-change` | YOK |  |
| 22 | Emniyet Bariyer Sağlığı | `safety-barrier-health` | YOK |  |
| 41 | Kontrol Etkinliği Motoru | `control-effectiveness` | YOK |  |
| 194 | Risk Değerlendirme Çalışma Alanı | `risk-assessment` | VAR | kendi ekranı |
| 195 | Risk Şablon Kütüphanesi | `risk-template-library` | VAR | kendi ekranı |
| 196 | Filo Yüksek Riskli İşler | `high-risk-work` | VAR | kendi ekranı |
| 36 | Tehlikeli Yük Acil Durum Müdahalesi | `dangerous-goods-response` | YOK |  |
| 93 | Acil Durum Hazırlığı | `emergency-readiness` | YOK |  |
| 132 | Filo Kontrol Kulesi | `fleet-control-tower` | YOK |  |
| 133 | Filo Risk Kümeleri | `fleet-risk-clusters` | YOK |  |
| 134 | Filo Öğrenme Merkezi | `fleet-learning` | YOK |  |
| 135 | Emniyet Performans Zekâsı | `safety-performance` | YOK |  |
| 125 | Emniyet Dijital İkizi | `safety-digital-twin` | YOK |  |

## Uyum, Mevzuat ve Assurance

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 39 | Mevzuat Kapsama Matrisi | `regulatory-coverage-matrix` | YOK |  |
| 61 | Uyum Çalışma Alanı | `compliance-workspace` | YOK |  |
| 69 | Uyum Merkezi | `regulatory-library` | YOK |  |
| 100 | Mevzuat Kontrol Merkezi | `regulatory-control` | YOK |  |
| 101 | Mevzuat İzlenebilirliği | `regulatory-trace` | KISMİ | Dijital uyum pasaportu |
| 107 | Ortak Mevzuat Şeması | `regulatory-schema` | YOK |  |
| 123 | Birleşik Mevzuat Kontrol Merkezi | `unified-regulatory` | YOK |  |
| 2 | Neden CONDITIONAL? – Açıklama Motoru | `why-engine` | KISMİ | "Neden?" açıklamaları |
| 31 | Gereksinim Ana Kaydı | `requirement-master` | KISMİ | Gereksinim taslakları |
| 32 | Uygulanabilirlik Kural Tasarımcısı | `applicability-rule-builder` | YOK |  |
| 33 | Operasyonel Kontrol Kütüphanesi | `operational-control-library` | YOK |  |
| 34 | Doğrulama Kapıları | `verification-gates` | YOK |  |
| 102 | Uygulanabilirlik Motoru | `applicability` | KISMİ | Dijital uyum pasaportu |
| 35 | Mevzuat Kaynak Yönetişimi | `regulatory-source-governance` | KISMİ | Kaynak taslakları |
| 43 | Mevzuat Değişiklik Radarı | `regulatory-change-radar` | YOK |  |
| 44 | Gelecek Mevzuat Simülasyon Alanı | `future-regulation-sandbox` | YOK |  |
| 45 | Mevzuat ve Emniyet Yapay Zekâ Sınırları | `regulatory-ai-governance` | YOK |  |
| 47 | Denizcilik Mevzuat Külliyatı | `regulatory-corpus` | YOK |  |
| 50 | Mevzuat Versiyon ve Değişiklik Sicili | `regulatory-change-register` | YOK |  |
| 51 | Mevzuat Değişiklik Etkisi | `regulatory-impact` | YOK |  |
| 105 | Mevzuat Versiyonları ve Değişiklik Etkisi | `regulatory-versioning` | YOK |  |
| 46 | ISM Tam Ürün Haritası | `ism-complete-map` | YOK |  |
| 98 | ISM Sertifikasyon Hazırlığı | `ism-certification` | YOK |  |
| 104 | ISM Gereksinim Kütüphanesi | `ism-requirements` | YOK |  |
| 106 | ISM Atomik Kontrolleri | `ism-atomic` | YOK |  |
| 70 | ISPS Güvenlik Kontrolü | `isps-security` | YOK |  |
| 71 | Balast Suyu Uyum Yönetimi | `bwm-compliance` | YOK |  |
| 73 | Yükleme Sınırı (Load Line) Kontrolü | `loadline-control` | YOK |  |
| 108 | SOLAS Kontrol Kütüphanesi | `solas-control` | YOK |  |
| 109 | SOLAS Bölüm Haritası | `solas-chapters` | YOK |  |
| 110 | STCW Kontrol Kütüphanesi | `stcw-control` | YOK |  |
| 117 | MLC Kontrol Kütüphanesi | `mlc-control` | YOK |  |
| 118 | Gemiadamı Refahı ve MLC | `seafarer-welfare` | YOK |  |
| 119 | MLC Sertifikasyonu ve DMLC | `mlc-certification` | YOK |  |
| 114 | MARPOL Kontrol Kütüphanesi | `marpol-control` | YOK |  |
| 116 | Çevresel Kayıtlar ve Kanıtlar | `environmental-records` | YOK |  |
| 37 | IMSBC / Tahıl Yükü Hazırlığı | `bulk-cargo-readiness` | YOK |  |
| 74 | Tehlikeli Yük Kontrolü | `imdg-control` | YOK |  |
| 88 | Yük Uygulanabilirlik Motoru | `cargo-applicability` | YOK |  |
| 48 | Sertifika ve Zorunlu Doküman Sicili | `cert-document-register` | KISMİ | Sertifika merkezi |
| 49 | PSC Hazırlığı | `psc-readiness-2026` | YOK |  |
| 75 | Yasal Sertifika ve PSC Hazırlığı | `statutory-readiness` | YOK |  |
| 159 | Sertifika Zekâ Merkezi | `certificate-command-center` | VAR | kendi ekranı |
| 160 | Sörvey Planlayıcısı | `survey-planner` | VAR | kendi ekranı |
| 161 | Sertifika Yenileme Akışı | `renewal-workflow` | VAR | kendi ekranı |
| 193 | Sörvey Öncesi Kontrol Listesi | `pre-survey-checklist` | VAR | kendi ekranı |
| 3 | Denetim ve Vetting Hafızası | `inspection-memory` | KISMİ | Endüstri güvencesi |
| 40 | Dijital Uyum Pasaportu | `vessel-compliance-passport` | VAR | Filo > Dijital uyum pasaportu |
| 62 | Denetime Hazır | `audit-ready` | VAR | kendi ekranı |
| 63 | SIRE / TMSA Hazırlığı | `industry-assurance` | VAR | kendi ekranı |
| 97 | Assurance ve Gözden Geçirme | `assurance-review` | YOK |  |
| 124 | Denetçi / Mevzuat Görünümü | `auditor-mode` | KISMİ | Denetime hazır iz |

## Doküman, Kanıt ve Bilgi

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 17 | Veri Güven Merkezi | `data-trust-center` | VAR | kendi ekranı |
| 42 | Kanıt Kalite Değerlendirmesi | `evidence-quality` | YOK |  |
| 96 | Kontrollü Bilgi Yönetimi | `controlled-knowledge` | KISMİ | Doküman revizyon karşılaştırma |
| 103 | Kanıt Grafiği | `evidence-graph` | KISMİ | Denetime hazır iz / veri güven merkezi |

## Platform, Entegrasyon ve Yapay Zekâ

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 65 | Entegrasyon Merkezi | `integration-hub` | YOK |  |
| 162 | Bağlayıcı Kataloğu | `connector-catalog` | YOK |  |
| 163 | Entegrasyon Eşleştirme ve Dönüşüm | `integration-mapping` | YOK |  |
| 164 | Entegrasyon Olay İzleme | `integration-events` | YOK |  |
| 165 | POSEIDON Copilot | `poseidon-copilot` | YOK |  |
| 166 | Karar Merkezi | `decision-center` | YOK |  |
| 167 | Öneri Gelen Kutusu | `recommendation-inbox` | YOK |  |
| 19 | Çevrimdışı Senkronizasyon ve Çakışma Merkezi | `offline-conflict-center` | VAR | kendi ekranı |
| 64 | Mobil / Çevrimdışı Operasyonlar | `mobile-operations` | KISMİ | Çevrimdışı römorkör/iş emri/olay akışları |
| 168 | Mobil Görev Merkezi | `mobile-task-center` | YOK |  |
| 169 | QR Varlık Tarama | `qr-asset-scan` | YOK |  |

## Yönetim ve Analitik

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 136 | Yönetim Yönetişimi | `management-governance` | YOK |  |
| 137 | Yönetimin Gözden Geçirmesi | `management-review` | YOK |  |
| 52 | Müşteri Başarısı ve Değer Takibi | `customer-value` | YOK |  |
| 54 | 30 Günlük Pilot Modu | `pilot-mode` | KISMİ | Pilot program |
| 66 | Ticari Paketler | `commercial-packages` | YOK |  |
| 67 | 7 Dakikalık Alıcı Demosu | `seven-minute-demo` | KISMİ | Gemi ve römorkör demo yolculukları |

## Sistem ve Ayarlar

| No | Ekran | Kimlik | Durum | Nerede |
|---|---|---|---|---|
| 15 | İş Akışı ve Onay Motoru | `workflow-engine` | YOK |  |
| 16 | Bildirim ve Eskalasyon Motoru | `notification-escalation` | VAR | kendi ekranı |
| 24 | Şirket/Tenant Konfigürasyonu ve Kurulum | `tenant-configuration` | KISMİ | Şirketler, Kullanıcılar ve yetkiler (parametre ekranı yok) |
| 25 | Sistem ve Entegrasyon Sağlığı | `system-health` | VAR | kendi ekranı |
| 26 | Canlı Ortam Hazırlık Kapısı | `production-readiness` | YOK |  |
| 53 | Excel’den POSEIDON’a Veri Aktarım Sihirbazı | `excel-migration` | VAR | kendi ekranı |
| 120 | Siber Emniyet Kontrol Kütüphanesi | `cyber-control` | YOK |  |
| 121 | Siber Hazırlık | `cyber-readiness` | YOK |  |
| 122 | Siber Olay Müdahalesi | `cyber-incident` | YOK |  |

## Ağaçta olmayan ek analiz ekranları

İK (52.01), parametre sicili (54.01), raporlama/dashboard (55.01): altyapılarının ilk dilimi var, kullanıcı ekranı yok.
