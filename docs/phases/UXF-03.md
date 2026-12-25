# UXF-03 — Parametreler ekranı ve değişiklik takvimi (21.12.2026)

Kaynak: PO UAT geri bildirimi 21.12.2026 (`docs/tasks/ux-feedback-20261221.md`, UXF-03); 54.01 Rev4 `contracts/parameters.v1.json`.
Durum: AUTHORED_UNVERIFIED (hedefli birim/bileşen testleri çalıştı; PostgreSQL/Docker entegrasyon testleri ERTELENDİ).

## Teslim edilen davranış
- **Parametre ızgarası** (`/app/tenant-configuration`): üstte grup seçimi (combobox, modül adına göre TR/EN), gösterim filtresi ve arama (ad, açıklama, teknik anahtar). Sütunlar: Ad (teknik anahtar ikincil), Açıklama, Geçerli değer, Varsayılan, Birim, Son değişiklik, İşlemler (Görüntüle / Düzenle / Varsayılana dön).
- **TR/EN katalog**: 354 tanımın tamamı için iş dilinde ad ve açıklama (`frontend/src/product/parameter-catalog.json`); grup adları `parameter-catalog.ts`.
- **Varsayılanlar**: kaynakta varsayılanı olan her tanım ızgarada gösterilir. Kiracı ayarları (76 basit INTEGER/BOOLEAN, TENANT kapsamlı, seçicisiz tanım) kayıt defterine eklendi (`ParameterRegistry.TenantSettings.cs`, `scripts/parameter_inventory.py` `tenant_setting` kuralı) ve onaylı öneri/karar akışıyla değiştirilebilir. PO kararı (21.12.2026) HIGH/derecesiz tanımların kaynak varsayılanını kurulum için kabul eder: şirket değeri yoksa etkin değer = varsayılan. **SAFETY** tanımların varsayılanı yalnız öneridir; şirket onaylı bir değer girene kadar UNCONFIGURED kalır ("Varsayılanı onaya gönder").
- **Düzenle / Varsayılana dön**: mevcut maker-checker akışını kullanır (öneri → başka yetkilinin onayı). Açık/kapalı değerler anahtar (switch) ile girilir.
- **Değişiklik takvimi** (`/schedule`): önceki ekran yalnız onaylı gelecek değerleri listeliyordu, yeni kayıt girilemiyordu. Artık açık öneriler + onaylı gelecek değişiklikler ızgarası; Yeni (parametre seç, değer, zorunlu başlangıç tarihi), Görüntüle, Düzenle (yazarın açık önerisini tek işlemde değiştirir: `replacesRevisionId`), Sil (yazar açık önerisini geri çeker: `WITHDRAWN`, kayıt silinmez). Onaylanmış plan geri çekilemez.
- **Backend**: `GET parameter-inventory` öğelerine `lastChangedAt`, `pendingChangeId`; `GET parameter-changes?state=PLANNED`; `POST parameter-changes/{id}/commands/withdraw` (config.draft, yalnız yazar, CSRF + Idempotency-Key + expectedVersion, denetim kaydı); migration `20261221201000_ParameterWithdrawal` (check constraint'ler + karar tetikleyicisi: WITHDRAWN yalnız yazar tarafından).

## Doğrulama
Bkz. alt ajan raporu (komutlar ve çıkış kodları). PostgreSQL entegrasyon testleri (`ParameterApiTests.Tenant_setting_defaults_planned_changes_and_author_only_withdrawal`, mevcut `ParameterApiTests`) ve OpenAPI/`api.d.ts` üretimi paket kapısına ERTELENDİ.
