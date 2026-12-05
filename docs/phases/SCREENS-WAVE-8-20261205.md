# SCREENS-WAVE-8 — bilgi ekranları ve teknik alanlar, sekizinci dalga

**Durum:** LOCALLY_VALIDATED_CI_PENDING, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP).

Dal `integration/full-screens-8-20261204` (taban: dalga 7, `ac51d171`).

| Paket | İçerik | Rapor | Bağımsız QA |
|---|---|---|---|
| Bilgi | Yük hazırlığı, emniyet kültürü, müşteri değeri, kayıtlar üzerinde soru (Copilot), gizli bildirim metinleri | `OPEN-KNOWLEDGE.md` | `982809c4` ACCEPT-WITH-NOTES |
| Alanlar | Günlük kayıt, duruş, iş emri, bakım işi, ekipman ve parça alanları; liman ve tedarikçi listesi | `FIELDS-WORK.md` | `44fa3fb9` ACCEPT-WITH-NOTES |
| UAT betikleri | Kilit, geri dönüş, yedek, yetki profilleri | `docs/uat-runbook.md` | `8bd82b08` ACCEPT-WITH-NOTES |

Son bağımsız QA: Copilot `fca12c04` ve birleştirme `d4594e5b` ACCEPT-WITH-NOTES. Notların düzeltmeleri `3712ccd4` (liste numarası) ve `5be12a12` (geri dönüşte kurallar korunur, test sırası) yeniden denetlenmedi.

- Birleştirme: iki paket de kural türü listesini değiştirdi; `Wave8CompanyRuleKinds` listeyi birleştirir, geri dönüş satırları korur.
- S1 sayıları 481 yazma rotası / 467 kritik rota / 492 kritik işlem, 14 gözlem.
- UAT: `Integration__TestPartner__Enabled` ve `Import__TrialCommitEnabled` artık `infra/uat/compose.uat.yaml` içinde. Copilot yalnız `TEST_EXTRACT` ile açılır; gerçek servis hiç çağrılmadı.

## Doğrulama (yerel, 05.12.2026, Windows, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build, EF model farkı | 0 hata, 0 uyarı; fark yok |
| Domain / Persistence / API (Integration hariç) | 2155 / 267 / 682 geçti |
| Typecheck, lint, OpenAPI, `api.d.ts`, rota envanteri | temiz, yeniden üretildi; 196/196 rota |
| Vitest, tam koşu (`0ad0127e`, yük altında) | 3705 geçti, 10 hata: 9'u bilinen `offline-shell-build` (Node 22), 1'i `WorkOrderWorkspace` 5 sn süre aşımı; üç durumu deneyen test üçe bölündü, kontroller aynı, tek başına geçti |
| Betik testleri (`0ad0127e`) | 738, 16'sı atlandı, hata yok |
| PostgreSQL testleri, tarayıcı, üretim derlemesi | DEFERRED, CI |

## Teşhis koşusu 47436791000, `3f02a61d` (yalnız yeni testler, PostgreSQL)

Persistence 144/144, API 89/90. Düşen `A_crew_assignment_is_named_without_the_person_...` test hatasıydı: kişi adı yazma yetkisi kaldırıldıktan sonra kayıt açılıyordu, sunucu haklı reddetti (`RecordReferenceApiTests.cs:205`). Kişi artık yetki kaldırılmadan kaydedilir; sunucu kuralı değişmedi.

Sonraki koşular: 47438346183 (`5be12a12`) persistence 145/145, API 89/90; aynı test bu kez iş emri adlarını okumak için gereken üç yetkiden ikisi eksik olduğundan düştü. 47440366830 (`989ead0b`) yalnız bu test: geçti. Geri dönüş testi `Wave8MigrationTests` gerçek sunucuda geçti.

## Açık

- Copilot P2: kısmen kaynaklı cümlede hangi sözlerin kaynağı olduğu gösterilmiyor. Gerçek şirket verisiyle açılmadan önce yapılmalı (`OPEN-KNOWLEDGE.md`).
- Doğrulanmış duruşun geri gönderilmesi yalnız sabit neden kodu saklar; düzeltilen sayım ekranda "düzeltildi" diye görünmez.
- Seçim listesinin sayfaları ortak bir an görüntüsü kullanmaz; iki sayfa arasında kaydedilen kayıt bir kez eksik veya iki kez görünebilir.
- Copilot, UAT, TR/EN dışı dillerin ve kılavuzların insan incelemesi, PO kabulü.

## Tam CI, `8c212dc7`: kırmızı (push 47442366656, pull_request 47442383001)

Yalnız "Offline user manual generator tests" düştü: `manual.test.ts:64`, iş emri kılavuzunun 1. adım görüntüsü TR ve EN kılavuzda iki kez. Neden: 2. adımın altındaki girintili madde numaralı listeyi ikiye bölüyordu; üretici ikinci listenin ilk maddesine görüntüyü yeniden koydu. Girintili maddeler (iş emri, sefer) adım cümlesine katıldı. Yerel: kılavuz testi 14/14, yardım vitest 1015/1015. Diğer bütün işler yeşildi.

## CI: API entegrasyon kapısı iki koşucuya bölündü

Koşu 47509445169 (`936fa997`): `persistence-and-security` içindeki "PostgreSQL integration tests" adımı süre sınırına takıldı; parça 1 ve 3 4047 s ve 4174 s'de geçti, parça 0, 2 ve 4 4193 s'de `INTERRUPTED_DEADLINE`. Aynı 4 çekirdekli koşucuda daha çok parça işe yaramaz; sonraki dalga ~100 API testi daha ekler.

Değişiklik:
- Yeni `api-gate-part` matris işi (`part: [0, 1]`, `fail-fast: false`). Her parça kendi sahipli S3'ü (`s3_gate.py --child-timeout 4380`) ve kendi ClamAV'ı ile `api_test_gate.py --scope integration --part i --parts n` koşar. Parça tüm entegrasyon yöntem kümesini kendisi keşfeder, kümeyi belirlenimci, ayrık ve tam olarak parçalara böler (`part_methods`), yalnız kendi payını yöntem süzgeciyle (tek parçada bile) 5 parçaya bölüp 4200 s sınırıyla koşar. Kanıtına keşfedilen küme (liste + sha256), atanan yöntemler, sonuçlar, işaretler ve yazdığı kritik yazma gözlem dosyalarının ad/sha256 listesini yazar; `api-gate-part-i` olarak yükler.
- `persistence-and-security` artık `needs: api-gate-part` ve `if: ${{ !cancelled() }}` ile parçalardan sonra koşar (parça düşse de koşar; atlanmış zorunlu iş geçmiş sayılırdı). Kendi adımlarını (gizli tarama, derleme, birim testleri, kalıcılık entegrasyon testleri, göç modeli, belge testleri, yayın) korur, parça kanıtlarını indirip `scripts/api_gate_merge.py --parts 2` ile birleştirir ve parça işlerinin sonucunu da `success` ister.
- Birleştirme şunları kanıtlamadan geçmez: her parça var ve bir kez; hepsi aynı keşfedilen kümeyi koştu (aynı sha256, liste ile tutarlı); atamalar kümenin yeniden hesaplanan belirlenimci bölüşümüyle aynı, ayrık ve tam çoklu küme; her parça `PASS_EXACT_PART_PENDING_MERGE`, kesin sayımlarla; taşınan gözlem dizinleri parçanın kaydettiği ad/sha256 listesiyle bire bir; kritik yazma kapsamı bütün parçaların gözlemlerinin birleşiminde (`evaluate_union`, aynı denetim alanı kontrolleri, aynı hedef commit/ağaç ve sözleşme özeti, her dosya kendi koşu kimliğine bağlı). Sonuç eskisi gibi `.runtime/api-gate/integration.json` (`PASS_EXACT_DISCOVERED_SCOPE`, `exit_code: 0`).
- Başarısız kanıt dökümü `scripts/show_api_gate_evidence.py` oldu; birleşik kanıtta her parçanın başarısız test adları, `file:line`, onaylanmış değerler, parça durumu/süresi, başlayıp bitmeyen işaretleri ve birleştirme nedenleri basılır.

Güvenceler değişmedi: aynı keşfedilen kapsam tam ve kesin koşulur, aynı kritik yazma kapsamı ve denetim alanı kontrolleri, aynı sahipli S3 ve çocuk süre sınırı, aynı ClamAV, aynı eşzamanlılık/iptal kuralı; zorunlu denetim adları (`persistence-and-security`, `frontend-and-browser`, `windows-automation`) aynı. Yerel: `py -m unittest discover -s scripts -p "test_*.py"`: 771 test, OK, 16 atlandı. Gerçek CI koşusu henüz yok.

Bağımsız inceleme (`936fa997..9c5544aa`): ACCEPT-WITH-NOTES. Zorunlu düzeltme yapıldı: elle iptal edilen bir koşuda zorunlu iş `if` ile atlanırsa geçmiş sayılabilirdi; iş artık `always()` ile koşar ve iptalde ilk adımı kırmızı biter. Parça kanıtları `overwrite: true` ile yüklenir, birleştirilen parça kanıtları `api-test-counts` içinde de saklanır. Açık (düşük): birleşik kanıt çevrimdışı yeniden oynatma aracında henüz okunmuyor (`run_ids`); birleştirme JSON türlerini katı denetlemiyor; birleştirme işi keşfi kendisi yeniden yapmıyor.
