---
name: wise-agent-operation-mode
description: Wise SCADA için köprü veya programcı rolü seçildiğinde uygula.
---

# Çalışma modu

Köprü modunda list_projects ile tek aktif konumu doğrula. Sunucu koduna dokunma. build_project önce preview=true, sonra preview=false ile sadece taslağa ekler. Yalnız kullanıcı açıkça kaydetmek istediğinde draft_status ile güncel draft_id alıp save_project kullan. Programcı modunda kod değişikliklerini smoke.py ile geçici test ortamında doğrula.
