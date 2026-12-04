# OPEN-GOVERNANCE — kapalı yönetişim adımlarının açılması

**Durum:** AUTHORED_UNVERIFIED. Yerel hedefli kontroller geçti; PostgreSQL testleri DEFERRED (yalnız CI). Kabul edilmedi.
Dal `feature/open-governance`, taban `85de62c9`. Dayanak: 04.12.2026 akşam kullanıcı kararı; 50.01 Rev3 §14-15, 60.01 (paragraf 239 ve 281), 63.04 §4-14 ve §23.

Bu paket SCREENS-MOC, SCREENS-VOYAGE ve SCREENS-MGMT-REVIEW raporlarındaki "kapalı adım" kararlarının yerine geçer.

## Ortak çözüm: şirket kuralı

Kaynağın şirkete bıraktığı altı kural `/app/tenant-configuration/rules` sekmesinden girilir. Bir kişi taslağı yazar (`config.draft`), kuralın geri çekilen ve önceki sürümleri dahil hiçbir metnini yazmamış başka bir kişi onaylar (`config.approve`). Onaylı sürüm değişmez; yeni sürüm eskisinin yerine geçer. Her sonuç kaydı kullandığı sürümü saklar ve gösterir. İfade her yerde "Şirketçe tanımlı"dır; uzman onayı, klas/bayrak kabulü veya mevzuata uygunluk iddiası yoktur. Onaylı kural yoksa ekran eksik kuralı ve girileceği yeri gösterir.

| Kural | Açtığı adım |
|---|---|
| `MOC_IMPACT_METHOD` | Değişikliğin etki değerlendirmesi, gönderme, inceleme, onay, uygulama, doğrulama, kapatma, geri dönüş |
| `ARRIVAL_CHECKLIST` | Varış değerlendirmesi ve atanmış Kaptanın serbest bırakma kararı |
| `VOYAGE_CLOSURE_RULE` | Sefer kapatma |
| `GOVERNANCE_REVIEW_POLICY`, `GOVERNANCE_MANDATE_POLICY`, `GOVERNANCE_INDEPENDENCE_POLICY` | Yönetim gözden geçirmesinde gönderme, bağımsız onay, taahhütler, doğrulama, etkinlik, kapatma, yeniden açma. Üçü birlikte gerekir; döngünün ilk gönderiminde sabitlenir |

## Uçlar (hepsi `DirectoryRead`; yazmalar NATIVE-COMMAND-1)

| Uç | İşlem | Yetki |
|---|---|---|
| `GET /api/v1/company-rules` (NATIVE-READ-1) | CompanyRuleList | `config.read` |
| `POST /api/v1/company-rules` | CompanyRuleSave | `config.draft`, insan |
| `POST /api/v1/company-rules/{id}/decision` | CompanyRuleDecide | `config.approve`, insan |
| `POST /api/v1/hse/mocs/{id}/impact` | MocImpactRecord | `hse.moc.write` |
| `POST /api/v1/hse/mocs/{id}/steps` | MocStepRecord | adıma göre `hse.moc.implement`, `hse.moc.verify`, `hse.moc.approve` |
| `POST /api/v1/vessels/{vessel}/voyages/{id}/closure` | VoyageClose | `operations.voyage.close` |
| `POST /api/v1/governance/reviews/{id}/steps` | ManagementReviewStepRecord | `governance.read` (sorumlu/değerlendiren), `governance.review.write` (gönderme), `governance.review.approve` ve kuraldaki yetkilendirme (karar) |

Değişen komutlar: varış değerlendirmesi (`ruleId`, `answers`) ve varış kararı (`conditions`).
Yeni yetkiler: `hse.moc.implement`, `hse.moc.verify`, `operations.voyage.close`, `governance.review.approve`.
Migration: `20261204152144_CompanyRulesAndSteps`. S1 kapsamı 427 rota / 415 kritik rota / 440 kritik işlem.

## Güvenlik sınırları

- UNKNOWN yanıtı hiçbir adımı geçirmez. MOC etkisi eksik kalır, sefer açık kalır, varışta açık konu ancak listenin izin verdiği alanda Kaptanın yazdığı önlemle kabul edilir. Bilinen FAIL her zaman engeller.
- Yazan veya gönderen karar veremez; komutta, ekran bayraklarında ve veritabanında denetlenir.
- Gizli emniyet bildirimleri değerlendirme, sayı veya sonuca girmez.
- Seed yalnız FICTIONAL taslak ekler (`--demo-fixtures`); onay veya karar eklemez.

## Bilinen sınırlar

- Kurallar kiracı genelidir; kaynak şirket (COMPANY) kapsamından söz eder. Bir kiracıda farklı kural isteyen birden çok şirket desteklenmez.
- Seferin yeniden açılması yoktur (kaynakta yok). Kapatma sonrası düzeltilen saat çelişki olarak görünür ve sefer yeniden kapatılabilir.
- Sistem etkiyi hesaplamaz; kişi şirket yöntemine göre yanıtlar. MOC adımları izin, PMS veya doküman kaydını değiştirmez.
- OpenAPI, `api.d.ts` ve rota anlık görüntüsü entegrasyonda üretilecek.

## Yerel sonuçlar

- Release derleme: 0 uyarı, 0 hata. Integration dışı testler: Domain 2033/2033, Persistence 254/254, Api 635/635.
- EF: bekleyen model değişikliği yok. Frontend typecheck ve lint: çıkış kodu 0.
- Vitest (tam): 3594 geçti, 9 kaldı. Kalanların hepsi `scripts/offline-shell-build.test.ts` içinde; yerel Node 22 için bilinen durum, CI'da doğrulanmalı.
- PostgreSQL testleri (`OpenGovernanceApiTests`, güncellenen `VoyageRecordTests` ve diğerleri): DEFERRED, yerelde çalıştırılmadı.
