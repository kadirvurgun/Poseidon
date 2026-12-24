---
key: watchkeeping
title: Vardiya ve dinlenme
roles: [Master, Crew / OOW, Shore Operations]
permissions: [crew.read, crew.work_rest.read, crew.work_rest.write, crew.work_rest.verify]
related: [fatigue-intelligence, crew-eligibility]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Mürettebatın gerçekleşen çalışma ve dinlenme sürelerini kaydeder ve başka birinin doğrulamasını sağlar. Doğrulanan kayıtlardan herhangi bir 24 saatteki ve 7 gündeki dinlenmeyi hesaplar.

## Kim kullanır
- **Zabit veya görevli personel:** süreleri kaydeder ve onaya gönderir.
- **Kaydı hazırlamayan başka bir yetkili:** kontrol edip doğrular.
- **Kaptan:** eksikleri ve belirtilen asgari sürenin altında kalan kişileri görür.

## Başlamadan önce
- Çalışma/dinlenme kayıtlarını okuma yetkisi ve gemiye erişim gerekir. Kaydetme ve doğrulama ayrı yetkilerdir.
- Kişinin bu gemide, kaydın sürelerini kapsayan bir ataması olmalıdır.
- Bütün saatler UTC'dir. Yerel saatle tutulan çizelgeyi önce UTC'ye çevirin.

## Adım adım
1. Gemiyi seçin. Tarih girmezseniz son yedi tam gün gösterilir.
2. **Çalışma ve dinlenme kaydı ekle**'yi açın. Kişiyi, kaydın başlangıcını ve bitişini girin.
3. **Zaman dilimi ekle** ile çalışma ve dinlenme sürelerini sırayla yazın. Bilmediğiniz süreyi boş bırakın. **Taslağı kaydet**'e basın.
4. Kaydı listeden açıp kontrol edin ve **Onaya gönder**'e basın.
5. Başka bir yetkili kaydı açar, kontrol ettiğini işaretler ve **Doğrula**'ya basar. Hata varsa gerekçe yazıp **Geri gönder**'i kullanır.
6. Doğrulanmış kayıtta hata bulursanız gerekçe yazarak **Yeniden aç**'ı kullanın.
7. **Aylık dinlenme saatleri kaydı** bölümünde denizciyi ve ayı seçin. Her satır bir gün, her hücre yarım saattir (UTC).
8. **Dinlenme**, **Çalışma** veya **Kaydedilmedi** fırçasını seçip hücrelere tıklayın ya da üzerlerinde sürükleyin. **Önceki günü kopyala** düzenli bir günü tekrarlar. **Ayı taslak olarak kaydet**'e, sonra **Onaya gönder**'e basın.
9. Başka bir yetkili ayı doğrular. Ardından denizci kendi kaydını, kaptan (veya kaptanın yetkilendirdiği kişi) da kaydı imzalar. İmza, oturum açmış kullanıcının eylemidir ve denetim kaydına yazılır; kimse başkası adına imzalayamaz.
10. İmzalı bir ay yeniden açılıp değiştirilirse yeni revizyon açılır. Önceki imzalar "önceki revizyon" olarak görünür kalır ve ay yeniden imzalanmalıdır.
11. **CSV indir** ve **PDF indir**, ayın gün sonuçları ve imzalarıyla bir kopyasını verir (denizcinin kopya alma hakkı vardır, MLC A2.3.12). Her indirme denetim kaydına yazılır.
12. Gün sütunları dinlenme, çalışma, kaydedilmemiş süre, dinlenme parçası sayısı, en uzun dinlenme ve onaylı şirket kuralının sonucunu gösterir. Onaylı kural yoksa her gün **Bilinmiyor** olur.

## Durumlar ne anlama gelir
- **Doğrulanmış kayıt yok:** hesaplanacak bilgi yok.
- **Kayıt eksik:** dönemin bir bölümü kayıtlı değil; o süre dinlenme sayılmaz.
- **Belirtilen asgari sürenin altında:** tam kayıtlı bir dönemde dinlenme, gösterilen sınırın altında.
- **Belirtilen asgari süre karşılanıyor, kurallar onaylanmadı:** hesap sınırın üstünde; ancak şirketin onaylı dinlenme kuralı olmadığı için uygunluk sonucu verilmez.
- **Dinlenme süreleri onaylı şirket kuralına uyuyor:** son 7 günün eksiksiz ve doğrulanmış kaydı, ikinci bir kişinin onayladığı kuralın (şirket kuralları sayfasında **Dinlenme süreleri**) her sınırına uyuyor.
- **24 saat nasıl sayılıyor:** onaylı dinlenme kuralı iki yöntemden birini ve dayandığı bayrak rehberini yazmalıdır. İkisinde de toplam dinlenme her 24 saatte ve her 7 günde denetlenir. Yöntem yalnız, dinlenmenin en çok iki parça olduğuna ve birinin yeterince uzun olduğuna hangi 24 saatte bakılacağını belirler. Sistem bayrağınızın hangi yöntemi kabul ettiğini bilmez.
- **İşin başından veya sonundan:** her iş başlangıcından 24 saat ileri, her iş bitişinden 24 saat geri.
- **Herhangi bir anda biten:** olası her 24 saat. Bir dinlenmeyi yalnız 24 saatin kenarı üçüncü parçaya bölüyorsa sonuç **Dinlenmenin nasıl bölündüğüne bir kişi bakmalı** olur ve bilinmiyor kalır.
- **Dinlenme sayılan en kısa süre:** onaylı dinlenme kuralı bunu da yazmalıdır; 1 ile 6 saat arası. MLC 2006 Standart A2.3 kısa molaların dinlenme olmadığını söyler, ama süre vermez: bu sayı şirketinizin seçimidir, mevzuattan alıntı değildir. Dinlenme diye yazılmış daha kısa süre her kontrolde çalışma sayılır. Süre yazılmamışsa sonuç **Onaylı dinlenme kuralı hangi en kısa sürenin dinlenme sayıldığını söylemiyor** olur ve bilinmiyor kalır.
- **Onaylı dinlenme kuralı 24 saatin nasıl sayıldığını söylemiyor:** eski kuralda yöntem yok. Yöntemi yazan yeni sürümü ikinci bir kişi onaylayana kadar sonuç bilinmiyor kalır.
- **İhlal listesi** bir ay için, doğrulanmış kayıtlarda onaylı kuralı bozan her günü gösterir (24 saatte 10 saat, 7 günde 77 saat, en çok iki parça ve birinin en az 6 saat olması, dinlenmeler arası en çok 14 saat). Değerlendirilemeyen günler ayrı sayılır, asla uygun gösterilmez.
- **İstisna iste**, MLC A2.3.14 kapsamındaki bir askıya almayı (geminin, gemidekilerin veya yükün emniyeti, başka gemilere veya tehlikedeki kişilere yardım) en çok 7 gün için kaydeder. Kararı ikinci bir kişi verir; isteyen kişi ve ilgili denizci veremez.
- Onaylı istisna ihlali silmez: gün listede "istisna kapsamında" olarak kalır ve telafi dinlenmesi verilmelidir.
- Listenin altındaki **CSV indir** ayın ihlallerini ve bilinmeyen günlerini verir; indirme denetlenir.
## Yapamazsınız / dikkat
- Eksik süreyi dinlenme olarak doldurmayın; yalnız gerçekte olanı yazın.
- Herhangi bir zamanda girdiğiniz, gönderdiğiniz veya yeniden açtığınız kaydı, önceki bir doğrulamadan önce olsa da doğrulayamazsınız.
- Aynı kişi için aynı saatlerde iki kayıt olamaz, başka bir gemide bile.
- Sağlık bilgisi veya hastalık nedeni yazmayın.
- İmzalar sistemde kaydedilir; ancak bayrak devleti gemide kâğıt veya onaylı kayıt isteyebilir. Bu yükümlülüğünüz sürer.
- Kaptan olarak yalnız bu gemide geçerli bir kaptan (Master) ataması olan kişi imzalayabilir. İmza, verildiği atamayla birlikte saklanır; atama sonradan biterse imza geçerli kalır ve kayıtta atamanın sona erdiği yazar.
- Kaptan, gemideki bir kişiyi kaptan adına imzalamaya yetkilendirebilir (MLC A2.3.12): ayın altındaki **Yetki ver** bölümünü açın; kişiyi, sürenin bitişini (en çok 184 gün) ve gerekçeyi seçin. Kaptan kendini yetkilendiremez. Yetkili kişi bundan sonra **Kaptan adına imzala** düğmesini görür; düğme yalnız yetki geçerliyken ve kaptan Kaptan atamasını sürdürürken çalışır. Kayıt, CSV ve PDF "Kaptan adına" ifadesini kişinin göreviyle birlikte gösterir. Kaptan (ya da yeni atanan kaptan) yetkiyi geri alabilir; önceden atılmış imzalar geçerli kalır ve yetkinin sona erdiğini gösterir. Her yetki verme ve geri alma denetim kaydına yazılır.

## Sorun olursa
- **Kişiyi ve saatleri kontrol edin:** dilimler sıralı, çakışmasız, kaydın içinde ve geçmişte olmalıdır.
- **Kişinin başka bir kaydı bu sürenin bir bölümünü kapsıyor:** listede o kaydı bulun ve onu düzeltin.
- **Süre, kişinin atamasının dışında:** atama tarihlerini kontrol edin.
- **Sonuç bilinmiyor:** **Yeniden dene**'ye basın. Aynı istek iki kez kaydedilmez.

## İlgili sayfalar
