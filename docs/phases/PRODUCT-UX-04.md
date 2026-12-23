# PRODUCT-UX-04 — Ekipman yaşam döngüsü ve kiracı parça kataloğu (MD-04, 13.12.2026)

Kaynak: `docs/analysis/product-ux-gap-20261211.md` §3 (MD-04) ve §2.2 (silme kuralı). Dal: `feature/product-ux-20261211`. Uygulamayı alt-ajan yaptı (worktree `agent-a508d4c064ad5a08e`); birleştirme ve doğrulamayı koordinatör yaptı.

Durum: **yerelde doğrulanmış alt paket, PUSH EDİLMEDİ.** Kimlik taban dalının CI'ı kırmızı. CI, bağımsız QA ve PostgreSQL testleri bekleniyor.

## Teslim edilen davranış

### Ekipman yaşam döngüsü (6419b82f API, 54d23d5d web)
- Durumlar: Taslak → Aktif ⇄ Pasif.
  - Taslak → Aktif: kod ve ad zorunlu. Eksikse 422 `required_fields_missing` döner ve eksik alanlar adıyla bildirilir.
  - Aktif ⇄ Pasif: 3–500 karakter gerekçe zorunlu.
  - Taslağa dönüş yoktur. Bilinmeyen bir durumdan ya da bilinmeyen bir duruma geçiş yapılamaz.
- Migration `20261212194543_EquipmentLifecycle`: `StatusChangedAt` ve `StatusReason` alanları eklendi, durum kontrol kısıtları kapalı listeye bağlandı.
- Komut: `POST /api/v1/equipment-hierarchy/{vessel}/{id}/status`.
  - Koruma: CSRF, idempotency makbuzu, `expectedVersion` (eski sürümde 409), ekipman yazma yetkisi.
  - Revizyon numarası artar ve revizyon anlık görüntüsü yazılır.
  - Denetlenmiş SaveChanges yolundan geçer; güvenlik kodu `EquipmentStatusChange`.
- Web: ekipman hiyerarşisi sayfasında durum gösterimi ve Aktifleştir / Pasife al komutları. Taslak uyarı renginde görünür, hiçbir zaman yeşil olmaz. Tanınmayan durum "Bilinmiyor" olarak gösterilir.
- **Karar:** taslak ekipman silinemez. Ekipmana yaklaşık 14 yerden başvuru var ve bir kısmında yabancı anahtar yok. Bu yüzden "kullanılmıyor" güvenilir biçimde belirlenemez; silme, revizyon geçmişini de yok ederdi.

### Kiracı parça kataloğu (8ec80a25 API, 8337ee87 web)
- Migration `20261212205521_PartCatalog`: yeni tablo `core.PartCatalogItems`.
  - (TenantId, Code) benzersiz.
  - Eşzamanlılık denetimi xmin ile.
- `/api/v1/part-catalog` uçları: liste, kayıt, oluştur, güncelle, durum, sil.
  - Yalnız yönetici kullanabilir.
  - Kullanılan parça silinmez, 409 `resource_in_use` döner. Henüz parçaya bağlanan bir tablo olmadığı için kullanım kontrolü şimdilik hep "kullanılmıyor" der; kontrol noktası işaretlendi.
  - Pasife almak gerekçe ister.
- Web: Tanımlamalar › Parça kataloğu sayfası. 17 dil, TR/EN yardım.
- Seed: isteğe bağlı `PartCatalogFixtures`. Dört KURGUSAL parça içerir, parça numaraları `FICT-` ile başlar (`docs/seed-data.md`).

## Doğrulama (yerel, 13.12.2026, dal 8337ee87)

| Kontrol | Sonuç |
|---|---|
| `Poseidon.slnx` Release build | 0 hata, 0 uyarı |
| has-pending-model-changes (alt-ajan, iki migration sonrası) | temiz |
| Domain: PartCatalogPolicy, EquipmentLifecyclePolicy | 7/7 |
| Persistence: PartCatalogFixtureTests | 2/2 |
| Api: EndpointProfileRegistry, WorkspaceMenuLabel | 5/5 |
| test_endpoint_profiles, test_s1_audit_contract | OK |
| tsc | 0 hata |
| Vitest: parça kataloğu, ekipman yaşam döngüsü, menü, kenar çubuğu, yardım, i18n | 16 dosya, 1208/1208 |
| Vitest: ekipman ve teknik (Part A birleşiminde) | 1278/1278 |
| PG: EquipmentLifecycleTests, PartCatalogTests, S1ScopeCoverageTests, DemoFixtureCommandPostgresTests | **DEFERRED** (Docker yanıt vermiyor) |
