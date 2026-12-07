---
key: reward-and-incentive
title: Ödül, takdir ve teşvik
roles: [DPA / HSEQ, Shore Operations, Crew, Tenant Admin]
permissions: [reward.nomination.create, reward.program.manage, reward.program.publish, reward.review.assign, reward.evidence.verify, reward.review.decide, reward.award.reserve, reward.award.approve, reward.fulfillment.record, reward.appeal.assign, reward.appeal.decide]
related: [recognition-review, idea-inbox, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Takdir programlarının ödül tarafını yürütür: puanlama rubrikleri ve ödül kataloğu, aday göstermelerin bağımsız incelemesi, puan defteri, bütçe ve stoka bağlı kontrollü ödüller ve itirazlar. Puan para değildir; bu sayfa para hareketi yapmaz.

## Kim kullanır
- **Program tasarımcısı:** rubrik ve katalog kalemi yazar, programın ödül modunu seçer (`reward.program.manage`).
- **Yayımlayan:** başkasının yazdığı rubrik veya katalog revizyonunu onaylar (`reward.program.publish`).
- **İnceleme koordinatörü:** incelemeyi açar, bağımsız inceleyici atar (`reward.review.assign`); kanıtı doğrular (`reward.evidence.verify`).
- **İnceleyici:** ölçütleri puanlar ve karar verir (`reward.review.decide`).
- **Ödül görevlisi:** ayırır (`reward.award.reserve`), bütçe sahibi olarak onaylar (`reward.award.approve`) ve iç teslimi kanıtla kaydeder (`reward.fulfillment.record`).
- **İtiraz koordinatörü ve inceleyicisi:** itirazı atar ve karara bağlar (`reward.appeal.assign`, `reward.appeal.decide`).
- **Aday gösterme yetkisi olan her çalışan:** kendi karara bağlanmış aday göstermelerini, kendi puanını ve ödüllerini görür, itiraz edebilir.

## Başlamadan önce
- Program ve aday göstermeler **Takdir** sayfasında yazılır. Ödül modu, program henüz taslakken burada seçilir.
- Puan veya kontrollü ödül programı yayımlanmış bir rubrik ister; serbest metin ölçütleri boş olmalıdır.
- Kontrollü ödül programı bütçe referansı, tutar ve para birimi ister.

## Adım adım
1. **Rubrik ve katalog:** **Yeni rubrik**'e basın, ağırlıkları tam 1 eden ölçütleri girin, taslağı kaydedip **Gönder**'e basın. Başka bir kişi **Onaylar**.
2. **Programlar:** taslak bir program seçin, **Mod**, **Rubrik** ve kontrollü ödülde bütçeyi girip **Kaydet**'e basın. Sonra programı Takdir sayfasında gönderip yayımlayın.
3. **Aday gösterme ve inceleme:** incelemedeki bir aday göstermeyi seçip **İncelemeyi aç**'a basın. Bağımsız bir inceleyici **Atayın** ve **Kanıtı doğrulayın**.
4. Atanan inceleyici her ölçüt için puan ve kanıt referansı girer, çıkar çatışması olmadığını belirtir, gerekçe yazar ve **Kararı kaydet**'e basar.
5. **Ödüller:** onaylı karardan yayımlanmış bir katalog kalemiyle **Ödül iste**; sonra **Ayır**, bütçe sahibi **Onayla** ve kanıt referansıyla **Teslimi onayla**.
6. **Puan defteri:** inceleyici gerekçeyle, kalan alacak kadar **Ters kayıt** yapabilir.
7. **İtirazlar:** alıcı karara bağlanmış incelemede **İtiraz et**'e basar; itiraz koordinatörü bağımsız bir inceleyici **Atar**, o da **Sonucu kaydeder**.

## Durumlar ne anlama gelir
- **Taslak / İncelemede / Yayımlandı / Kullanımdan kalktı:** rubrik veya katalog revizyonunun yaşam döngüsü. Yayımlanmış revizyon değişmez; kullanımdan kalkan yeni kullanıma sunulmaz.
- **Engelli:** bağımsız inceleyici yok; inceleme bekler, asla kendiliğinden onaylanmaz.
- **Olası mükerrer:** başka bir aday gösterme aynı olayı anlatıyor; bir kişi karar verir, hiçbir şey silinmez.
- **Bilinmiyor (gri):** bir puan eksik; asla sıfır sayılmaz.
- **İstendi / Ayrıldı / Onaylandı / Teslim edildi / İade edildi / İptal edildi:** ödül durumları. Mali iade burada yapılmadığı için iade, taahhüt edilen bütçeyi serbest bırakmaz.
- **Karar korundu / Karar bozuldu / Yeniden değerlendir:** itiraz sonuçları. Bozma ve yeniden değerlendirme kalan puanı ters kaydeder; kişi hakkında olumsuz bir şey yazılmaz.

## Yapamazsınız / dikkat
- Kimse kendi rubriğini onaylayamaz, kendi aday gösterilmesini veya kendi yazdığını inceleyemez, ayırdığı veya alacağı ödülü onaylayamaz. Aynı kişinin ikinci hesabı aynı kişi sayılır.
- Program sınırını aşan toplam reddedilir, kırpılmaz.
- Herkese açık sıralama ve yapay zekâ önerisi yoktur. Ödül ve puan işe alım, işten çıkarma, terfi, disiplin veya sağlık kararında kullanılmaz.
- Hiçbir alana sağlık verisi veya gizli bildirimcinin kimliğini yazmayın.
- Dış gönderim, parasal ödül, ekip aday gösterme, defter düzeltmesi, duyuru ve rapor dışa aktarımı bu sürümde yoktur.

## Sorun olursa
- **Bu adım için bağımsız değilsiniz:** başka bir yetkili kişi işlemi yapmalıdır.
- **Toplam program sınırının üstünde:** puanları kontrol edin; sunucu bunları azaltmaz.
- **Stok kalmadı / Yeterli bütçe yok:** başka bir ayırma aldı; hiçbir şey değişmedi.
- **Kaydı başka biri değiştirdi:** sayfayı yeniden yükleyip tekrar deneyin.

## İlgili sayfalar
