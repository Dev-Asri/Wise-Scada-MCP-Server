# Kullanım kılavuzu

> Wise SCADA, Fultek firmasına ait bir üründür. Wise SCADA MCP Server (Unofficial) bağımsız bir projedir. Fultek veya Wise SCADA ekibiyle resmî ya da kurumsal bir bağı yoktur. Fultek bu projeyi geliştirmez, onaylamaz veya desteklemez.

[English](guide.md) · [Türkçe](guide.tr.md)

 1. İstemciyi bağlama
[Kurulum adımlarını](../README.tr.md) tamamlayın. mcpServers nesnesini destekleyen istemcilerde örnek yolu Resolve-Path çıktısıyla değiştirin. Yapılandırmayı kaydedip istemciyi yeniden başlatın.

```json
{
  "mcpServers": {
    "wise-scada": {
      "command": "C:\\WiseMCP\\bin\\Release\\net48\\WiseScadaMCPServer.exe",
      "args": ["--stdio"]
    }
  }
}
```

Önce list_projects, ardından project_info çağırın. Hem klasörü hem ekran kimliklerini doğrulayın. Benzer adlı projelerde select_project ile tam yolu belirtin. Yanlış hedef seçili kalıyorsa WISE_PROJECT değerini kontrol edin. Etkileşimli onay istiyorsanız paneli manuel modda açık tutun.

 2. Depo seviyesi uygulaması
DemoTank ekranı ve DemoLevel etiketi bulunmayan çevrimdışı bir deneme kopyası kullanın. build_project aracına aşağıdaki parametreleri verin. Bu örnek yalnızca temsili bir değer gösterir.

```json
{
  "preview": true,
  "plan": {
    "tags": [{"name":"DemoLevel","initial":42.5}],
    "screens": [{"name":"DemoTank","width":640,"height":420,"controls":[
      {"name":"LevelBar","kind":"Gauge","x":30,"y":60,"width":580,"tag":"DemoLevel"}
    ]}]
  }
}
```

Önerilen eklemeleri inceleyin. Mevcut bir ekran değişecekse durun. Taslak oluşturmak için preview değerini false yapıp yineleyin.
list_screens içinde DemoTank ekranını bulun. Sayısal kimliği get_screen aracına verip gösterge bağlantısını denetleyin. compare_projects ile taslağı asılla karşılaştırın.
audit_project ve audit_tag_bindings çalıştırın. check_scripts için seçili project_id değerini kullanın. Test örneğinde bu değer "source" olur. Taslağı editörde açmadan önce tanıları inceleyin.
Kaydetmeden bitirmek için taslağın bu çalışmaya ait olduğunu doğrulayıp güncel draft_id değerini discard_draft aracına verin. Saklamak için önce yedek alın, farkları tekrar inceleyin ve save_project öncesinde açık onay alın.

[Genişletilmiş plan](../Examples/example.json) ekran 1 ve Button_0 üzerinde de değişiklik yapar. Önce kimlikleri inceleyin. Plan ayrıca trend, iki pompa düğmesi, 85 üzerinde yüksek seviye alarmı ve Level okuyan bir betik ekler. Alarm davranışını ve düğme işlemlerini yalıtılmış Runtime ortamında ayrıca sınayın.

 3. Örnek istekler
> Pump1 etiketinin nesne, alarm ve betiklerdeki kullanımlarını bul. Bulguları ekrana göre grupla, çözülemeyen bağlantıları ayrı göster. Dosyaya yazma.

> TIA oturumlarını listele. Seçimimden sonra DB içindeki BOOL alanlarını yerel pompa etiketleriyle karşılaştır. Aktarım önermeden önce ad ve tür çakışmalarını bildir.

> Pompa sembollerini önizle. Seçimimi bekle, ardından seçtiğim sembolü Pump1 ile bağlayan bir taslak hazırla. Oluşan nesne adını bildir ve kaydetmeden dur.

 4. Sorun giderme
- **Araçlar görünmüyor.** EXE yolunu, --stdio parametresini ve yanındaki DLL dosyalarını kontrol edin. Eksik başvuruları görmek için PowerShell üzerinden Release derleyin.
- **Kaydetme çakışması.** İki kopyayı da koruyun. compare_projects ile dış değişiklikleri belirleyip incelemeyi tekrarlayın. Eski taslak kimliğini veya onarım parmak izini tekrar kullanmayın.
- **TIA oturumu bulunamadı.** Açık projeyi, Openness yetkilerini ve çıktı klasöründeki WiseScada.TiaReader.exe dosyasını kontrol edin. Etiket karşılaştırmadan önce read_tia_project ile verileri yenileyin.
- **Kayıt sonrası beklenmeyen sonuç.** Düzenlemeyi durdurun. Etkilenen dizinin kopyasını alın. Geri yükleme kararı öncesinde yedeği ayrı açıp ekranları, betikleri ve etiket bağlantılarını kontrol edin.

[MCP araç dizini](tools.tr.md) · [Ekran görüntüleri](gallery.tr.md)
