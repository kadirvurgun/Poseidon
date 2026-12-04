# SCREENS-WAVE-3 — eksik analiz ekranları, üçüncü dalga (kayıt girilen ekranlar)

**Durum:** LOCALLY_VALIDATED_QA_AND_CI_PENDING, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP).

Dal `integration/full-screens-3-20261204` (taban: dalga 2, PR #62). "Açıldı" = rota, sunucu yetkisi, gerçek kayıt, yazma akışı ve kılavuz var; alan bütünlüğü ve PO kabulü değil.

| Paket | Ekran | Rapor |
|---|---|---|
| Değişiklik yönetimi (50.01 §14-15) | `management-of-change` | `SCREENS-MOC.md` |
| İK izin ve devamsızlık (52.01 HR09) | `people-workspace` içinde bölüm | `SCREENS-HR-LEAVE.md` |
| Vardiya devri, sefer, varış değerlendirmesi (60.01) | `watch-handover`, `voyage-live`, `arrival-readiness` | `SCREENS-VOYAGE.md` |
| Yönetimin gözden geçirmesi (63.04) | `management-review`, `management-governance` | `SCREENS-MGMT-REVIEW.md` |

S1 yazma kapsamı kullanıcının açık onayıyla (04.12.2026) 30 işlem genişledi: 345 yazma rotası, 335 kritik rota, 360 kritik işlem. Mevcut kayıt veya denetim gevşetilmedi. Dört yeni migration, yeni yetkiler hiçbir rol paketinde yok.

## Kaynak gereği kapalı kalan adımlar

- Değişiklik yönetimi: etki hesabı olmadığı için gönderme, inceleme ve onay kapalı (50.01 §14). Taslak, düzenleme ve iptal açık.
- Varış değerlendirmesi: uzman onaylı kontrol listesi olmadığı için serbest bırakma yok; yalnız bekletme veya ret.
- Yönetimin gözden geçirmesi: yönetişim politikası parametreleri olmadığı için onay, taahhüt açma, etkinlik ve kapatma yok (63.04 §23).
- İzin: yasal hak hesabı yok; bakiye, ikinci kişinin onayladığı şirket girişi olmadan "yapılandırılmadı".

Davranış değişikliği: `management-review` artık salt okunur pano değil, bu kaydın ekranıdır. Yalnız denetim veya emniyet yetkisi olan kullanıcı bu menüyü görmez; aynı listeler kendi ekranlarında durur.

## Doğrulama (yerel, 04.12.2026, Windows, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build | 0 hata, 0 uyarı |
| EF bekleyen model farkı | yok |
| Domain / Persistence / API (Integration hariç) | 1837 / 214 / 570 geçti |
| Typecheck, lint, OpenAPI ve rota dışa aktarımı | temiz (573 yol) |
| PostgreSQL testleri, migration'ların gerçek veritabanına uygulanması, S1 kritik yazma gözlemi | DEFERRED, CI |
| Tarayıcı yolculuğu, üretim derlemesi | DEFERRED, CI |

Rota envanteri (`regression_inventory.py`): 196 ekranın 161'i rotalı, 5'i yalnız API, 30'u yok.

## Açık

Bağımsız QA, CI, UAT, TR/EN dışı dillerin ve kılavuzların insan incelemesi, PO kabulü. Paketlerin eksikleri kendi raporlarında.

## Bağımsız QA, `a5c99aba`: REJECT (04.12.2026)

- Yüksek: varış değerlendirmesi, kaydedenin yetkisiyle hesaplanan emniyet, mürettebat ve teknik özeti yetkisiz okuyucuya veriyordu (gizli bildirim dahil). İzin talebini düzenleyen kişi, araya başka düzenleme girince onaylayabiliyordu; İK departmanında da aynı açık vardı.
- Orta: insan olmayan üyelik izin kararı verebiliyor, vardiya devri imzalayabiliyordu. Düşük: vardiya devri ve değişiklik yönetiminde yazar dışlama açıkları; geçmiş tabloları yalnız uygulama düzeyinde korunuyor (mevcut kalıp, açık).
- Düzeltme `8e800928`..`465d2885`, yeni migration `20261204092035_CumulativeDecisionAuthors`. Yerel: Domain 1841, Persistence 217, API 581 (Integration hariç) geçti. PostgreSQL testleri DEFERRED, yeniden QA bekliyor.

## Yeniden QA ve ilk CI koşusu, `3909cc7d` (04.12.2026)

- Yeniden bağımsız QA: ACCEPT-WITH-NOTES, yeşil CI şartıyla.
- CI kırmızı (push 47312451603, pull_request 47312464923; iki koşuda aynı sonuç): 1290 PostgreSQL testinden 3'ü düştü. Diğer işler yeşil.
- `Crew_planning_reviews_need_a_human_membership` (AI ve Service): test hatası. Plan komutunda görev yeri yerine ayrılan atama alanı dolduruluyordu, sunucu bunu doğru reddetti (`CrewPlanningTests.cs:198`, düşen adım `:203`). Test düzeltildi.
- `Reading_writing_and_attendance_...`: düşen adım bilinmiyor. CI kanıtı yalnız satır verir (`ManagementReviewApiTests.cs:110`, `:115`), kod okuması o satırlarda bir hata göstermedi. Test, kontroller aynı kalarak dört teste bölündü; sonraki koşu düşen adımı adıyla verir. Gemi kapsamlı hesap artık gemi yetkisiyle açıkça kuruluyor. Bu madde çözülmüş sayılmaz.

## İkinci CI koşusu, `ac5920fd` (04.12.2026): kırmızı

Aynı 3 test düştü (1293'ün 1290'ı geçti; push 47324189522, pull_request 47324200046).

- Mürettebat testi (AI ve Service, `CrewPlanningTests.cs:203`): ilk düzeltme doğruydu ama yetmedi. Yeterlilik tanımının açıklaması 19 karakterdi, kural en az 20 ister (`CrewPlanning.cs:33`). Test metni düzeltildi.
- Yönetim gözden geçirmesi: düşen kural artık `A_review_reader_neither_creates_nor_gets_the_choices_of_the_editor` (`:117`). **Neden bilinmiyor**, iddia gevşetilmedi. Kanıt yalnız satır taşıdığı için kapıya beklenen ve gelen değer eklendi: yalnız HTTP durum adları ve `SecurityEventCodes` içindeki kodlar yazılır, başka her değer `UNLISTED` olur.

## Üçüncü CI koşusu, `3521c26a` (04.12.2026): kırmızı; neden bulundu

- pull_request 47333068516: 1293 testin 1292'si geçti, yalnız yönetim gözden geçirmesi testi düştü (beklenen Forbidden, gelen OK). push 47333058096: veritabanı testleri 3000 sn süre sınırına takıldı (aynı testler önceki koşuda 2146 sn sürmüştü; koşucu hızı değişken).
- Teşhis dalı `diag/review-options-20261204` (koşu 47346127459, yalnız bu test, sentetik veri): "okuyucu" hesabın tüm yönetişim yetkileri duruyordu. Test projesinde aynı adlı iki `ReviewActor` var; tek yetkiyle çağrılınca C# hesap türü alan öbürünü seçer. **Test hatası; okuyucuya erişim açılmamıştı.** Yardımcı `GovernanceActor` oldu, iddialar aynı.
- Aynı koşunun gösterdiği ürün tutarsızlığı düzeltildi: düzenleme yetkisi olan ama insan olmayan hesap kaydı açamıyor, düzenleyici seçeneklerini okuyabiliyordu. Artık ikisi de aynı kuralı kullanır, test eklendi.
- Süre bütçesi: kapı 3000 -> 4200 sn, çocuk süreç 3180 -> 4380 sn, iş 70 -> 95 dk; 5 test grubu (dalga 4'ten). Test kümesi ve iddialar değişmedi.

## Dördüncü CI koşusu, `43110ff1` (04.12.2026): testler geçti, son kapı kırmızı

1293 PostgreSQL testinin hepsi geçti, 360 kritik işlemin hepsi gözlendi (push 47352202578, pull_request 47352215812). 18.799 denetim satırının 14'ü kuralı karşılamadı: değişiklik kaydının gemi satırı (`MocVessel`) ve yönetim toplantısı olgusu (`ManagementReviewFact`) denetim özetinde sahip kayda bağını yazmıyordu. Diğer satır kayıtlarındaki `Binding: OwnerReference` alanı eklendi; kişi ve metin yine yazılmaz. Kapı değişmedi.
