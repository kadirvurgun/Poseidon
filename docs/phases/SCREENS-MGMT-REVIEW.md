# SCREENS-MGMT-REVIEW — Yönetim gözden geçirmesi ve yönetim kararları ekranları

**Durum:** AUTHORED_UNVERIFIED. Yerel Docker'sız kontroller geçti; PostgreSQL testleri DEFERRED. Kabul edilmedi.
Dal `feature/screens-mgmt-review`, taban `093a4887`.
Gereksinim: 13.05 `management-review` ve `management-governance`; 63.04 §4-14, §20, §23.

## Teslim edilen

- `/app/management-review[?id=]`: gözden geçirme açma, plan, gündem, bağlı kayıtlar, toplantı başlangıcı ve bitişi, katılım, notlar, tutanak, iptal.
- `/app/management-governance[?id=]`: kararlar; sorumlusu, termini, ölçütü ve etki değerlendiricisi olan taahhüt önerileri; eksikler; geçmiş.
- İki ekran tek kaydı gösterir ve birbirine bağlanır. Menü, arama, 17 dil, TR ve EN kılavuz hazır.
- Plan, tutanak ve karar metni değişmez revizyonlardır. Toplantı kaydı da değişmez: düzeltme, gerekçeli yeni kayıttır ve özgün kayıt görünür kalır.
- Gündeme yalnız mevcut kayıtlar bağlanır: yayımlanmış doküman (ISPS hariç), denetim, bulgu, risk değerlendirmesi, değişiklik. Her biri kendi modülünün okuma kuralı ve gemi kapsamı ile çözülür. Yetki dışı bağ adla, kimlikle veya sayıyla görünmez; kaydetme onu silmez.
- Emniyet raporu, soruşturma ve aksiyon bir girdi türü değildir. Uçlar emniyet tablolarını hiç okumaz.
- Şema `governance`: `ManagementReviews`, `ManagementReviewItems`, `ManagementReviewFacts`, `ManagementReviewEvents`. Migration `20261204082014_ManagementReview`.
- `ManagementReviewFixtures`: isteğe bağlı, idempotent, şirket başına bir FICTIONAL boş taslak.

## Kapalı adımlar

63.04 §23, yönetişim politikası parametreleri yokken onayı, karar onayını, taahhüt açmayı, etkinlik değerlendirmesini ve kapatmayı kapatır. `governance.review.policy_ref`, `governance.mandate.policy_ref` ve `governance.independence.policy_ref` bu üründe `NOT_IMPLEMENTED` ve geri dönüşleri `BLOCK`. Bu yüzden:

- Gönderme, onay, taahhüt açma, tamamlama, etkinlik, kapatma ve yeniden açma için **uç yoktur**. Hiç başarılı olamayacak bir işlem S1 sözleşmesine eklenmedi.
- `governance_policy` her metnin eksik listesinde kalır. `approvalState` her zaman `POLICY_UNAVAILABLE`, `currentUse` her zaman `UNASSESSED`.
- İki ekran da nedeni üstte yazar.

Sonuç: "bağımsız onay/kapatma" ve "onaydan sonra değişmez" bugün çalıştırılamaz. Her revizyonun yazarı saklanır; görev ayrılığı politika gelince uygulanabilir.

## Uçlar (`/api/v1/governance`)

Okuma için `governance.read` ve şirket genelinde kapsam gerekir. Yazma için ayrıca `governance.review.write` ve insan hesabı gerekir. Katılım kaydı ve listesi `governance.attendance.read` ister. Hiçbir yetki rol paketine eklenmedi.

| Uç | İşlem | Başarılı (2xx) HTTP testi (`DirectoryWorkspaceTests`) |
|---|---|---|
| `GET reviews`, `GET reviews/{id}`, `GET review-options` | ManagementReviewList, Read, Options | S1 yazma işlemi değil |
| `POST reviews` | ManagementReviewCreate | `A_review_is_planned_held_and_minuted_and_its_decisions_stay_proposals` |
| `PUT reviews/{id}/draft` | ManagementReviewDraftSave | aynı test: plan, karar ve tutanak |
| `POST reviews/{id}/facts` | ManagementReviewFactRecord | aynı test: başlangıç, katılım, düzeltme, bitiş |
| `POST reviews/{id}/cancel` | ManagementReviewCancel | `A_cancelled_review_keeps_its_reason_and_can_be_planned_again` |

Bu testler PostgreSQL ister ve henüz koşmadı. S1 sayıları kullanıcının açık onayıyla 322→326 rota, 312→316 kritik rota, 337→341 kritik işlem oldu. Mevcut kayıt veya denetim gevşetilmedi.

## Davranış değişikliği

`management-review` önceden salt okunur bir gösterge ekranıydı ve emniyet olayı sayıları içeriyordu. `CommandDashboards` kaydından çıkarıldı; artık gerçek kayıt ekranıdır. Yalnız denetim veya emniyet yetkisi olanlar bu menüyü artık görmez. Aynı listeler kendi ekranlarında durur.

## Kaynaktan sapmalar ve yapılmayanlar

1. Yalnız şirket kapsamı var; gemi kapsamlı gözden geçirme yok.
2. Gözden geçirme `policyRef` olmadan açılabilir, çünkü politika kaydı yok. Onay bu yüzden kapalıdır.
3. Dondurulmuş girdi listesi yok; bağ, kaydın güncel revizyonunu gösterir.
4. Hedef, gösterge, eğilim, yükseltme, CAPA veya kaynak kayda devir, çevrimdışı giriş ve dışa aktarma yok.
5. Toplantı kaydı düzeltmesinin ayrı bir inceleyeni yok; gerekçe ve özgün kayıt görünür.
6. Karşı görüş (`DISSENT`) kaydı sunulmuyor; §8 onun için görünürlük politikası ister.
7. Sertifika, mevzuat incelemesi ve denetim paketi bağlanamıyor.
8. Kaynak ayırma kararında bütçe alanı yok. Termin düz tarihtir; takvim kuralı ve gecikme hesabı yok.
9. Kaynağın ayrıntılı yetkileri üç yetkide toplandı. Taahhüt sorumlusu ile değerlendirici farkı hesap kimliğine göre denetlenir.
10. Eşzamanlılık `If-Match` yerine gövdede `expectedVersion` ile yapılır (depo kuralı).
11. Hesaplarda ad yok (52.02); kişiler rol ve hesap numarasının başı ile görünür.
12. TR ve EN dışındaki diller makine taslağıdır; kılavuzlar `reviewed: false`, ekran görüntüsü yok.

## Doğrulama (yerel, 04.12.2026, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build (`Poseidon.slnx`) | 0 hata, 0 uyarı |
| Domain testleri, Integration hariç | 1804 geçti |
| Persistence testleri, Integration hariç | 208 geçti |
| Api testleri, Integration hariç | 564 geçti |
| `dotnet ef migrations has-pending-model-changes` | Bekleyen değişiklik yok |
| Frontend typecheck, eslint (tümü) | Temiz |
| Vitest, etkilenen 37 dosya | 1414 geçti |
| `manual.test.ts` (`--experimental-strip-types`) | 14 geçti |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated`, `test_regression_inventory` | 6, 1, 4, 15 geçti |

İlk koşuda iki test kalmıştı: ekran sayısı 50→49 (gösterge ekranı çıkarıldı) ve henüz yazılmamış menü etiketi. İkisi düzeltildi ve yeniden koştu.
Girdi sorgularının SQL'e çevrildiği, kalıcı olmayan bir denemeyle veritabanı olmadan görüldü.

**DEFERRED (CI):** bütün PostgreSQL testleri; `ManagementReviewApiTests` içindeki 6 test, S1 rota envanteri ve kritik yazma kapsamı dahil. Migration gerçek PostgreSQL'e uygulanmadı. Tarayıcı yolculuğu ve üretim derlemesi koşmadı.

## Entegrasyonda yapılacaklar

1. OpenAPI, `api.d.ts` ve `route-snapshot.v1.json` bir kez yeniden üretilecek.
2. Başka dalda migration, S1 işlemi veya gösterge ekranı değişikliği varsa model anlık görüntüsü, S1 sayıları ve `CommandDashboardsTests` içindeki 49 birlikte denetlenecek.
3. Yetkiler rollere atanmadan ekranlar kimsenin menüsünde görünmez.
4. Bağımsız QA, CI ve PO kabulü bekliyor.
