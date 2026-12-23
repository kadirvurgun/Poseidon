---
key: risk-periodic-review
title: Risk periyodik gözden geçirme
roles: [Crew, Master, DPA / HSEQ]
permissions: [hse.risk.read, hse.risk.approve]
related: [risk-assessment, risk-register, risk-control-matrix, tenant-configuration]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Onaylı risk değerlendirmelerinin gözden geçirme tarihlerini takvim gibi gösterir ve geçerliliği yeniden onaylama kararını kaydeder.

## Kim kullanır
- **Master, DPA / HSEQ:** listeleri okur (`hse.risk.read`).
- **Risk onay yetkisi olan kişi:** gözden geçirme kararı verir (`hse.risk.approve`).

## Başlamadan önce
- Karar için risk onay yetkisi gerekir.
- Şirketin risk gözden geçirme aralıkları onaylanmış olmalıdır.

## Adım adım
1. Takvimden bir değerlendirme seçin.
2. Esas tarih, aralık ve kalan riski okuyun.
3. Gerekçeyi yazın.
4. **Geçerliliği onayla** veya **Revize gerekli** düğmesine basın.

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
