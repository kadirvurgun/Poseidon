---
key: risk-register
title: Risk sicili
roles: [Crew, Master, DPA / HSEQ]
permissions: [hse.risk.read, hse.risk.approve]
related: [risk-assessment, risk-periodic-review, risk-control-matrix, tenant-configuration]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Yetkili olduğunuz gemilerin bütün risk değerlendirmelerini, en yüksek kalan riski ve gözden geçirme durumunu tek listede gösterir.

## Kim kullanır
- **Master, DPA / HSEQ:** listeleri okur (`hse.risk.read`).
- **Risk onay yetkisi olan kişi:** gözden geçirme kararı verir (`hse.risk.approve`).

## Başlamadan önce
- Risk okuma yetkisi (`hse.risk.read`) gerekir.

## Adım adım
1. Liste yetki kapsamınızdaki bütün gemileri gösterir. **Gemi** veya durum süzgeciyle daraltın.
2. Bir satıra veya **Görüntüle** düğmesine basın; tam o değerlendirme açılır.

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
