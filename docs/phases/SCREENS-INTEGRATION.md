# SCREENS-INTEGRATION — Bağlantı tanımları, alan eşlemeleri ve veri alışverişi kayıtları

**Durum:** AUTHORED_UNVERIFIED. Yerel Docker'sız kontroller geçti; PostgreSQL testleri DEFERRED. Kabul edilmedi.
Dal `feature/screens-integration`, taban `b5ed4362`.
Gereksinim: 13.05 `connector-catalog`, `integration-mapping`, `integration-events`, `integration-hub`; 63.02 §3-7, §9, §18, §19 (p64-172, p365-404, p515-904).

## Teslim edilen

- `/app/connector-catalog[?id=]`: şirket başına bağlantı tanımı; taslak, düzenleme, incelemeye gönderme, bağımsız karar, yeni sürüm, kullanımdan kaldırma (p64-126, p515-629).
- `/app/integration-mapping[?id=]`: kaynak alandan hedef alana eşleme; kapalı dönüştürme adımları, onaydan sonra değişmez sürüm, elle girilen örnek değerlerle denetim (p128-172, p635-784). Örnek değerler ve sonuç saklanmaz.
- `/app/integration-events`: içe aktarma dosyaları, mutabakat raporları, denetim içe aktarmaları, kişinin çevrimdışı değişiklik yanıtları, davet e-postaları ve bildirim servisi. Her liste sahibinin okuma kuralını kullanır. 63.02 §9 olay defteri için çalışan bir görev gerekir; liste `NOT_CONFIGURED` yazar.
- `/app/integration-hub`: bağlantı tanımları ve eşleme listeleri eklendi; eski "kayıt yok" bölümü kalktı.
- Gizli bilgi: yalnız depodaki kaydın adı ve sürümü tutulur. Değere benzeyen metin her serbest alanda reddedilir, saklanmaz ve günlüğe yazılmaz. Adres ve kayıt adı, yazma veya onay yetkisi olmayan okuyucuya gönderilmez.
- Adres: yalnız işletmecinin `Integration:EndpointPolicies` listesinden (kiracı, şirket, kod, https adresi) seçilir. Liste yoksa arayüz tanımı incelemeye gönderilemez ve ekran bunu yazar.
- Şema `integration`: `Definitions`, `DefinitionRevisions`, `DefinitionDecisions`. Migration `20261204095700_IntegrationDefinitions`.
- `IntegrationFixtures`: isteğe bağlı, idempotent, yalnız FICTIONAL taslaklar. Veritabanı sentetik bir tanımın onaylanmasını reddeder.
- Menü, arama, 17 dil, TR ve EN kılavuz hazır.

## Kapalı adımlar

Etkinleştirme, duraklatma, iptal, bağlantı denemesi, webhook alma ve gönderim için **uç yoktur**. Bunlar kaynak sistem kaydı, bağdaştırıcı, gizli bilgi aracısı ve çalışan görev ister (63.02 §18); üründe yoktur. Onay yalnız metni kapsar.

- `runtimeState` her zaman `NOT_CONFIGURED`, `healthState` her zaman `UNKNOWN`. Etkinleştirme engelleri listesi hiç boş değildir. Veritabanında `ACTIVE` durumu yoktur; ekran da başka bir değeri reddeder.
- Pakette dışarıya ağ çağrısı ve arka plan görevi yoktur.

## Yetki ve görev ayrılığı

Altı yetki: `integration.connector.read/.write/.approve`, `integration.mapping.read/.write/.approve`. Hiçbir rol paketine eklenmedi. Şirket genelinde kapsam gerekir; eşleme okumak için bağlantı okuma yetkisi de gerekir. Yazma ve karar için tam bir insan hesabı şarttır.
Herhangi bir sürümün herhangi bir yazarı karar veremez. Kural komutta, `canDecide` bayrağında ve veritabanı denetim kısıtında uygulanır; üç kişilik test yazıldı.

## Uçlar (`/api/v1/integration`)

| Uç | İşlem | Başarılı (2xx) HTTP testi (`DirectoryWorkspaceTests`, `IntegrationApiTests.cs`) |
|---|---|---|
| `GET connectors`, `connector-options`, `connectors/{id}` | ConnectorList, Options, Read | S1 yazma işlemi değil |
| `POST connectors` | ConnectorCreate | `A_connector_is_approved_by_a_third_person_and_is_still_not_connected` |
| `PUT connectors/{id}/draft` | ConnectorDraftSave | aynı test |
| `POST connectors/{id}/submit` | ConnectorSubmit | aynı test |
| `POST connectors/{id}/decision` | ConnectorDecide | aynı test |
| `POST connectors/{id}/revise` | ConnectorRevise | aynı test |
| `POST connectors/{id}/retire` | ConnectorRetire | aynı test |
| `GET mappings`, `mapping-options`, `mappings/{id}` | IntegrationMappingList, Options, Read | S1 yazma işlemi değil |
| `POST mappings` | IntegrationMappingCreate | `A_mapping_is_checked_with_sample_values_approved_by_a_third_person_and_keeps_its_connector_in_use` |
| `PUT mappings/{id}/draft` | IntegrationMappingDraftSave | aynı test |
| `POST mappings/{id}/submit` | IntegrationMappingSubmit | aynı test |
| `POST mappings/{id}/decision` | IntegrationMappingDecide | aynı test |
| `POST mappings/{id}/revise` | IntegrationMappingRevise | aynı test |
| `POST mappings/{id}/retire` | IntegrationMappingRetire | aynı test |
| `POST mappings/{id}/dry-run` | IntegrationMappingDryRun | aynı test; iş kaydı yazmaz |

S1 sayıları kullanıcının açık onayıyla 358 rota, 347 kritik rota, 372 kritik işlem oldu. Mevcut kayıt veya denetim gevşetilmedi.

## Kaynaktan sapmalar ve yapılmayanlar

1. `VALIDATED` ayrı bir durum değil; denetimler gönderirken ve onaylarken çalışır. İptal (revoke), kullanımdan kaldırma ile birleşti.
2. Onay, iade ve red için kaynakta üç ayrı yetki var; burada tek onay yetkisi.
3. Yalnız şirket kapsamı var; `vesselIds`, istenen etkinleştirme zamanı, sağlayıcı ve şema kayıtları yok.
4. İzinli adres listesi bir kayıt değil, işletmeci yapılandırmasıdır.
5. Eşleme hedefleri dört içe aktarma şablonudur (gemi, mürettebat, sertifika, ekipman) ve yalnız gelen veri içindir. Giden veri eşlemesi yoktur; iki yönlü tanım gönderilemez.
6. `ENUM_MAP`, `UNIT_CONVERT`, `LOOKUP_REF`, doğrulama ve köken profilleri yok. Formül veya kod çalıştırılmaz. En çok 100 atama (kaynakta 1000).
7. Örnek denetimi yalnız eşlemeyi sınar; hedef modülün kuralları ve mevcut kayıtlara bağlar denetlenmez.
8. `SFTP_MANIFEST` her zaman 422 ile reddedilir.
9. Onaylanan eşleme içe aktarma ekranı tarafından kullanılmaz; o bağ bir bağdaştırıcı ister.
10. İçe aktarma listesi yalnız kişinin bu oturumdaki dosyalarını gösterir (sahibinin kuralı). Çevrimdışı emniyet raporları listede yoktur.
11. Eşzamanlılık `If-Match` yerine gövdede `expectedVersion` ile yapılır (depo kuralı).
12. TR ve EN dışındaki diller makine taslağıdır; kılavuzlar `reviewed: false`, ekran görüntüsü yok.

## Doğrulama (yerel, 04.12.2026, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build (`Poseidon.slnx`) | 0 hata, 0 uyarı |
| Domain testleri, Integration hariç | 1899 geçti |
| Persistence testleri, Integration hariç | 222 geçti |
| Api testleri, Integration hariç | 579 geçti |
| `dotnet ef migrations has-pending-model-changes` | Bekleyen değişiklik yok |
| Frontend typecheck; eslint (`src/product`, `src/help`, `App.tsx`) | Temiz |
| Vitest, etkilenen 39 dosya (1404 test) | İlk koşuda 1402 geçti, 2 kaldı; ikisi aşağıda |
| `manual.test.ts` (`--experimental-strip-types`) | 14 geçti |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_critical_write_coverage`, `test_i18n_untranslated`, `test_regression_inventory` | 6, 1, 31, 4, 15 geçti |

İlk vitest koşusunda kalanlar: EN kılavuzunda yasak `data:` dizisi (cümle düzeltildi) ve `messages.test.ts` içinde 5 saniye süre aşımı (paralel yük altında). İki dosya yeniden koştu: 953 test geçti, süre aşan test 1,5 saniye sürdü.

**DEFERRED (CI):** bütün PostgreSQL testleri; `IntegrationApiTests` içindeki 7 test, S1 rota envanteri ve kritik yazma kapsamı dahil. Migration gerçek PostgreSQL'e uygulanmadı. Tarayıcı yolculuğu ve üretim derlemesi koşmadı.

## Entegrasyonda yapılacaklar

1. OpenAPI, `api.d.ts` ve `route-snapshot.v1.json` bir kez yeniden üretilecek. Ekran tipleri elle yazılmış kapalı çözücülerdir, üretilen dosyayı beklemez.
2. Başka dalda migration, S1 işlemi veya gösterge ekranı değişikliği varsa model anlık görüntüsü, S1 sayıları ve `CommandDashboardsTests` içindeki 50 birlikte denetlenecek.
3. Yetkiler rollere atanmadan `connector-catalog` ve `integration-mapping` kimsenin menüsünde görünmez.
4. Bağımsız QA, CI ve PO kabulü bekliyor.
