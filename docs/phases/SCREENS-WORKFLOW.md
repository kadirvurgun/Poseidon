# SCREENS-WORKFLOW — İş akışı ve onaylar

**Durum:** AUTHORED_UNVERIFIED. Yerel Docker'sız kontroller geçti; PostgreSQL testleri DEFERRED. Kabul edilmedi.
Dal `feature/screens-workflow`, taban `68f47a40`.
Gereksinim: 13.02 paragraph:111 `workflow-engine`; 54.03 Rev4 §2-§11, §17, §23.

## Teslim edilen

- `/app/workflow-engine`: kodda bugün gerçekten var olan onay adımları. 22 kayıt türü için gereken izin veya gemi ataması, yalnız insan kararı, karar veremeyen kişiler, adım sırası ve olası kararlar gösterilir.
- Bekleyen kayıtlar: mevcut iş listeleri ve sahip modülün okuma kuralı kullanılır. Okuyanın göremediği tür yanıtta hiç yoktur. Okunamayan listede sayı yoktur; sıfır yazılmaz. Gizli emniyet bildirimleri ve soruşturmaları listede yoktur ve sayılmaz.
- `/app/workflow-engine?id=`: şirket başına sürümlü iş akışı tanımı; taslak, denetim, incelemeye gönderme, bağımsız karar, yeni sürüm, kullanımdan kaldırma. Yeni taslağı sunucu modülün bugünkü adımlarıyla doldurur.
- Denetim: tek başlangıç, ulaşılabilir adımlar, çıkmaz ve döngü yok, paralel dalların doğru birleşmesi, onaya giden her yolda insan kararı. Modülün bir adımı eksikse, atlanıyorsa, tekrarlanıyorsa veya sırası bozuksa metin gönderilemez ve onaylanamaz.
- Örnek denemesi: yalnız uydurma değer ve kişi. Boş veya okunamayan değer "hayır" sayılmaz, deneme durur. Kendi gönderdiğine karar vermek ve iki kez karar vermek de durdurur. Hiçbir şey saklanmaz, hiçbir kayıt okunmaz.
- Süre, hatırlatma ve vekâlet bölümü salt okunurdur: vekâlet kullanıcılar sayfasındadır; hatırlatma ve üst kişiye bildirme saatleri "Henüz uygulanmadı", süre "Yapılandırılmadı" yazar.
- Şema `workflow`: `Definitions`, `DefinitionRevisions`, `DefinitionDecisions`. Migration `20261204120511_WorkflowDefinitions`.
- `WorkflowFixtures`: isteğe bağlı, idempotent, yalnız FICTIONAL ve eksik taslaklar.
- Menü, arama, 17 dil, TR ve EN kılavuz hazır.

## Kapalı adımlar

Tanımı yayınlamak, başlatmak, gerçek kayda uygulamak veya kişiye iş vermek için **uç yoktur**. Modüllerin durum kuralları, görev ayrılığı ve insan kararı kodda kalır; hiçbir modül tanım okumaz.

- `runtimeState` her zaman `NOT_RUNNING`. Engel listesi hiç boş değildir: modül kuralları, yürütücü yok, doğrulanmış onaycı listesi yok, iş günü takvimi yok, iş akışı bildirimi yok. Ekran başka bir değeri reddeder.
- Kaynaktaki D03-01 (takvim, tatil, saat dilimi, gerçek onaycı eşlemesi), D03-02 ve D03-03 kararları açık olduğu için yayın kapalıdır.
- Onaylı metin yeşil veya etkin görünmez; "Metin onaylandı" ve "Çalışmıyor" yazar.

## Yetki ve görev ayrılığı

Üç yetki: `workflow.read`, `workflow.draft`, `workflow.approve`. Hiçbir rol paketine eklenmedi. Tanımlar için şirket genelinde kapsam gerekir. Yazma ve karar için tam bir insan hesabı şarttır.
Herhangi bir sürümün herhangi bir yazarı veya göndereni karar veremez. Kural komutta, `canDecide` bayrağında ve veritabanı denetim kısıtında uygulanır.

## Uçlar (`/api/v1/workflows`)

| Uç | İşlem | Başarılı (2xx) HTTP testi (`DirectoryWorkspaceTests`, `WorkflowApiTests.cs`) |
|---|---|---|
| `GET steps` | WorkflowStepList | `The_step_view_follows_the_reading_right_of_every_module` |
| `GET definitions`, `definition-options`, `definitions/{id}` | WorkflowDefinitionList, Options, Read | S1 yazma işlemi değil |
| `POST definitions` | WorkflowDefinitionCreate | `A_workflow_text_is_approved_by_a_third_person_and_still_runs_nothing` |
| `PUT definitions/{id}/draft` | WorkflowDefinitionDraftSave | aynı test |
| `POST definitions/{id}/submit` | WorkflowDefinitionSubmit | aynı test |
| `POST definitions/{id}/decision` | WorkflowDefinitionDecide | aynı test |
| `POST definitions/{id}/revise` | WorkflowDefinitionRevise | aynı test |
| `POST definitions/{id}/retire` | WorkflowDefinitionRetire | aynı test |
| `POST definitions/{id}/simulate` | WorkflowDefinitionSimulate | `A_text_without_the_modules_decision_is_stored_but_never_submitted_and_a_sample_is_never_stored` |

S1 sayıları: 404 yazma rotası, 392 kritik rota, 417 kritik işlem, 12 gözlem. Bu testler yazıldı ama koşmadı (DEFERRED).

## Kaynaktan sapmalar ve yapılmayanlar

1. `VALIDATED` ve `PUBLISHED` durumları yok; denetim gönderirken ve onaylarken çalışır.
2. `COMMAND` ve `NOTIFY` adımları reddedilir; üründe komut kataloğu ve iş akışı bildirimi yoktur.
3. Koşullar iç içe değildir: "hepsi" veya "biri" ile en çok 10 sınama. Yalnız kayıt türünün bilinen alanları kullanılır.
4. Geçerlilik tarihi, yönlendirme bağı, takvim ve süre yok.
5. Onaycı, modülün kendi kuralı veya adı belirlenen kişilerdir; rol ve unvan eşlemesi yok. Modül adımında tam bir kişi karar verir.
6. Ek karar, modülün son kararından önce gelmelidir. Modülün adımı yalnız modülün verebildiği kararları sunar.
7. Bir kişi bir denemede yalnız bir kez karar verir; bu, kaynaktan daha sıkıdır.
8. Onay, iade ve red için tek onay yetkisi var. Kod şirket içinde tektir (kaynakta kiracı içinde).
9. Aynı seçimden aynı adıma iki koşullu çıkış çizilemez. Görsel çizim aracı yok; adımlar liste olarak düzenlenir.
10. Eşzamanlılık `If-Match` yerine gövdede `expectedVersion` ile yapılır (depo kuralı).
11. Adım listesi ürünün bütün kararlarını kapsamaz (kontrollü belge, iş emri, yeterlilik, mevzuat incelemesi, mutabakat yok). Ekran bunu yazar.
12. Liste, kuralları koddan elle aktarır. Bir modülün kuralı değişirse `WorkflowCatalog` da değişmelidir; testler izin adlarının üründe var olduğunu ve personel kararlarının insan kararı listesinde olduğunu denetler, diğer alanları modül koduyla karşılaştırmaz.
13. TR ve EN dışındaki diller makine taslağıdır; kılavuzlar `reviewed: false`, ekran görüntüsü yok.

**Bulgu (kapandı):** `ParameterEndpoints.Decide` otomasyon hesabını reddetmiyordu. Entegrasyonda düzeltildi: karar tam bir insan üyeliği ister (403 `human_actor_required`), adım listesi de böyle gösterir.

## Doğrulama (yerel, 04.12.2026, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build (`Poseidon.slnx`) | 0 hata, 0 uyarı |
| Domain testleri, Integration hariç | 1970 geçti |
| Persistence testleri, Integration hariç | 236 geçti |
| Api testleri, Integration hariç | 624 geçti |
| `dotnet ef migrations has-pending-model-changes` | Bekleyen değişiklik yok |
| Frontend typecheck; eslint (`src/product`, `src/help`, `App.tsx`) | Temiz |
| Vitest, kendi ve etkilenen 35 dosya (1385 test) | İlk koşuda 1384 geçti, 1 kaldı (aşağıda) |
| `manual.test.ts` (`--experimental-strip-types`) | 14 geçti |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_critical_write_coverage`, `test_i18n_untranslated`, `test_regression_inventory` | 6, 1, 31, 4, 15 geçti |
| `secret_scan.py --mode repository` | Tamamlandı: 5738 dosya, 172 bulgu; hiçbiri bu paketin 61 dosyasında değil (dosyalar ayrıca tek tek tarandı, bulgu yok) |

Kalan vitest testi `HelpPanel.test.tsx` içinde 5 saniye süre aşımıdır (paralel yük altında). Dosya tek başına yeniden koştu: 16 test geçti.

**DEFERRED (CI):** bütün PostgreSQL testleri; `WorkflowApiTests` içindeki 5 test, S1 rota envanteri ve kritik yazma kapsamı dahil. Migration ve denetim kısıtları gerçek PostgreSQL'e uygulanmadı. Tarayıcı yolculuğu ve üretim derlemesi koşmadı.

## Entegrasyonda yapılacaklar

1. OpenAPI, `api.d.ts` ve `route-snapshot.v1.json` bir kez yeniden üretilecek. Ekran tipleri elle yazılmış kapalı çözücülerdir.
2. Başka dalda migration veya S1 işlemi varsa model anlık görüntüsü ve S1 sayıları birlikte denetlenecek.
3. Yetkiler rollere atanmadan sayfa kimsenin menüsünde görünmez.
4. `integration-definition-api.ts`, `IntegrationDefinitionForms.tsx` ve `IntegrationDefinitionWorkspace.tsx` içindeki ortak yardımcılar dışa açıldı; davranış değişmedi.
5. Bağımsız QA, CI ve PO kabulü bekliyor.
