---
key: risk-control-matrix
title: Risk kontrol matrisi
roles: [Crew, Master, DPA / HSEQ]
permissions: [hse.risk.read, hse.risk.approve]
related: [risk-assessment, risk-register, risk-periodic-review, tenant-configuration]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir değerlendirmenin tehlikelerini mevcut ve önerilen kontrollerle, başlangıç ve kalan riskle birlikte matris olarak gösterir.

## Kim kullanır
- **Master, DPA / HSEQ:** listeleri okur (`hse.risk.read`).
- **Risk onay yetkisi olan kişi:** gözden geçirme kararı verir (`hse.risk.approve`).

## Başlamadan önce
- Bir gemi seçilmelidir.

## Adım adım
1. Gemiyi seçin.
2. Değerlendirmeyi seçin.
3. Mevcut kontrolü olmayan tehlikeleri işaretli satırlardan bulun.

## Durumlar ne anlama gelir
- **Güncel / Yaklaşıyor / Gecikmiş:** şirket aralığına göre gözden geçirme tarihi.
- **Aralık yok:** şirket bu iş türü için aralık onaylamadı; tarih bilinmiyor, güncel sayılmaz.
- **Revize gerekli:** bir kişi değerlendirmenin yeniden yazılmasını istedi.
- **Değerlendirilmedi / Yöntem yok:** risk sonucu bilinmiyor.

## Yapamazsınız / dikkat
- Değerlendirmeyi yazan kişi gözden geçiremez.
- Gözden geçirme izin, uzman onayı veya emniyet kararı değildir.
- Sistem hiçbir değerlendirmeyi kendisi onaylamaz.

## Sorun olursa
- **Gözden geçirme aralığı onaylanmadı:** Yapılandırma › Şirket kurallarında risk gözden geçirme aralıkları onaylanmalıdır.

## İlgili sayfalar
