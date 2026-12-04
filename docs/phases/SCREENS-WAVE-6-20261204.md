# SCREENS-WAVE-6 — eksik analiz ekranları, altıncı dalga

**Durum:** LOCALLY_VALIDATED_QA_AND_CI_PENDING, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP).

Dal `integration/full-screens-6-20261204` (taban: dalga 5, PR #65).

| Paket | İçerik | Rapor |
|---|---|---|
| Kalan ekranlar B | 10 ekran kimliği; kayıt girilenler: öneri takibi, takdir | `SCREENS-REMAINING-B.md` |
| Yük ve tehlikeli madde | `cargo-applicability`, `imdg-control`, `bulk-cargo-readiness`, `dangerous-goods-response` | `SCREENS-CARGO.md` |
| İş akışı (54.03) | `workflow-engine` | `SCREENS-WORKFLOW.md` |

Rota envanteri (`regression_inventory.py`): 196 ekranın 196'sı rotalı. Bu **tamamlandı demek değildir**: rota, sunucu yetkisi ve kılavuz vardır; alan bütünlüğü, açık uzman kararları ve PO kabulü ayrıdır. `commercial-packages` ve `seven-minute-demo` var olan ekranlara yönlenir.

S1 yazma kapsamı 24 rota genişledi (kullanıcı onayı 04.12.2026): 421 yazma rotası, 409 kritik rota, 434 kritik işlem, 12 gözlem. Üç yeni migration (`20261204115246`, `20261204120026`, `20261204120511`). Yeni yetkiler hiçbir rol paketinde yok.

## Kaynak gereği kapalı kalanlar

- Yük: sınıflandırma onayı, gözlemin geçti sayılması, uygulanmaz beyanı (uzman onaylı kural kaynağı yok). Sonuç yalnız NOT_READY veya UNKNOWN.
- İş akışı: tanım gerçek kayıtta çalışmaz (54.03 D03-01..03 açık, çalıştırıcı yok).
- Copilot: yanıt yok (onaylı model yok). Emniyet kültürü, müşteri değeri: ölçü tanımı ve yöntem yok.

## Davranış değişikliği

Parametre değişikliği kararı artık tam bir insan üyeliği ister; yetkisi olan otomasyon hesabı 403 `human_actor_required` alır (iş akışı paketinin bulgusu).

## Doğrulama (yerel, 04.12.2026, Windows, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build, EF model farkı | 0 hata, 0 uyarı; fark yok |
| Domain / Persistence / API (Integration hariç) | 2022 / 251 / 633 geçti |
| Typecheck, lint, OpenAPI ve rota dışa aktarımı | temiz |
| Vitest, tam koşu | 3584 geçti, 9 hata; hepsi `offline-shell-build` (yerel Node 22, proje 26.13 ister; CI'da geçer) |
| Script testleri | 695 koşu, 15 atlandı, hata yok |
| PostgreSQL testleri, migration gerçek sunucuda, S1 kritik yazma gözlemi, tarayıcı, üretim derlemesi | DEFERRED, CI |

## Açık

Bağımsız QA, CI, UAT, TR/EN dışı dillerin ve kılavuzların insan incelemesi, PO kabulü.

## Bağımsız QA, `2d4d9523` (04.12.2026): REJECT

İnsan kararı, görev ayrılığı, gizlilik ve UNKNOWN kurallarında ihlal bulunmadı. Kapatılanlar:

- Yüksek: `CommandDashboardApiTests` menü beklentisi yeni `regulatory-ai-governance` ekranını içermiyordu.
- Orta: iş akışı migration'ının geri alması entegrasyon tablosunun şirket anahtarını düşürüyordu. Satır silindi; `MigrationRollbackTests` her migration'da geri almanın yalnız kendi yabancı anahtarlarını düşürdüğünü denetler (kasıtlı geri alınamaz olanlar hariç).
- Düşük: iptal edilen öneri yeniden açılabilir (17.01 paragraph:871, `CLOSED/CANCELLED→OPEN`). `reward.program.publish` karar yetkisi sayılır. Parametre kararında insan üyeliği commit öncesi yeniden denetlenir.
- Dalga 3 ve 4'ten gelen iki test hatası kendi dallarında düzeltildi.

Açık, düşük: yük dosyası yazarı düzeltip yeniden göndererek NOT_READY'yi UNKNOWN yapabilir (hazır olamaz); `cargo_operation_active` gizli bir seferin sürdüğünü sezdirir; takdir edilen kişi sürüm numarasını görür.

## Yeni testler gerçek PostgreSQL'de (04.12.2026, teşhis dalı, birleştirilmez)

Koşu 47348090040: 113 testin 15'i düştü, Persistence 144/144 geçti. Bu dalgada bulunanlar:

- **Ürün hatası, yüksek:** takdir programı ve adaylık düzenlemesi "kaydedildi" dönüyor ama yazılmıyordu. Şirket alt sorgusundaki `AsNoTracking` bütün sorguya uygulanıyordu. Düzeltildi; aynı desen diğer uçlarda tarandı, başka örnek bulunmadı. Yerel kapı ve kod incelemesi bunu yakalamamıştı.
- **Ürün hatası:** isteğe bağlı kurgusal iş akışı verisi sürüm numarası yazmıyordu. Düzeltildi.
- Test hataları: insan işareti olmayan test hesabı; iptalden sonra yeniden açma beklentisi; refah ekranı testinde gemiyle aynı kimliği taşıyan kurgusal kişi (artık kendi kimliği olan bir kişiyle denetlenir).

Düzeltmeden sonra 15 testin hepsi geçti (47350693064, 47352142427).

## Delta QA, `c8e4127b` (04.12.2026): ACCEPT-WITH-NOTES, yeşil CI şartıyla

Yüksek veya orta bulgu yok. Bağımsız veri akışı taraması (1293 okuma, 959 değişiklik noktası) `AsNoTracking` hatasını başka uçta bulmadı. Dalga 3 (`43110ff1`), 4 (`2c7c1017`) ve 5 (`e7688878`) ACCEPT.

Kapatılan notlar: iptalden yeniden açma API testi, kılavuzda iptal ve yeniden açma, takip edilmeyen takdir kaydında yazmayı durduran koruma. Bu üç küçük değişiklik QA görmedi.

Açık, düşük: yeniden açılan önerinin sorumlusu yetkisini yitirmişse yeniden planlanana kadar kimse ilerletemez; `MigrationRollbackTests` yalnız yabancı anahtarlara bakar; parametre kararının commit öncesi insan denetimi yönetim ekranından açılan üyeliklerde istek başındaki durumu görür.

## CI, `85de62c9` (04.12.2026, pull_request 47356388894): testler geçti, son kapı kırmızı

1351 PostgreSQL testinin hepsi geçti, 434 kritik işlemin hepsi gözlendi. Kapı yalnız dalga 3'ün iki denetim özetindeki 14 satırda durdu (20.325 satır içinde); düzeltmesi birleştirildi.
