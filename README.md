# RL Boss Game (ArenaRL)

เกมต่อสู้ดาบ 1 ต่อ 1 ใน Unity ของโครงงานวิทยาการคอมพิวเตอร์ 01418499 มหาวิทยาลัยเกษตรศาสตร์ ใช้ทดสอบบอสที่เทรนด้วย self-play PPO (Unity ML-Agents) เทียบกับบอสที่เขียนด้วยมือ ตอนนี้มีบอส FSM, BT, BT-WR (behavior tree ที่สุ่มท่าแบบถ่วงน้ำหนัก) และ Random ส่วนบอส RL ยังไม่ได้เทรน กติกาเป็นเวอร์ชัน v42 และตัวละครเป็นรอบ R11

## เปิดโปรเจกต์บนเครื่องใหม่

1. ติดตั้ง **Unity 6000.3.29f1** (Unity 6.3 LTS) ผ่าน Unity Hub ให้ตรงกับ `ProjectSettings/ProjectVersion.txt`
2. Clone repo พร้อม **Git LFS** เพราะโมเดล ภาพ เสียง และไฟล์ Blender เก็บด้วย Git LFS ใช้ GitHub Desktop ซึ่งดึง LFS ให้เอง หรือใช้คำสั่ง

   ```powershell
   git lfs install
   git clone https://github.com/MamboZZZ/Rl-boss-game.git
   ```

   ปุ่ม **Download ZIP** ของ GitHub ใส่แค่ไฟล์ pointer ของ LFS ไม่ใส่ตัวไฟล์ ([GitHub Docs](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/managing-repository-settings/managing-git-lfs-objects-in-archives-of-your-repository)) โมเดลและภาพจึงจะเสีย ยกเว้นเจ้าของ repo เปิดตัวเลือก *Include Git LFS objects in archives* ไว้
3. ใน Unity Hub กด **Add** แล้วเลือกโฟลเดอร์ที่ clone มา การเปิดครั้งแรกต้อง import ไฟล์และดาวน์โหลด package (ML-Agents 4.0.3, URP 17.3.0) จึงใช้เวลาหลายนาที
4. ฉาก `Assets/ArenaRL/Scenes/Arena.unity` จะเปิดเอง กด **Play** แล้วเลือกโหมดในเมนู

## วิธีเล่น

โหมด **Player vs AI** ให้เลือกบอสหนึ่งตัว ส่วนโหมด **AI vs AI** ให้บอสสองตัวสู้กันเอง

| การกระทำ | ปุ่ม |
|---|---|
| เดินหน้า / ถอย | W / S |
| เดินข้าง | A / D |
| หันตัวและเล็ง | เมาส์ |
| โจมตี | คลิกซ้าย (หรือ F) |
| บล็อก (กดค้าง) | คลิกขวา (หรือ G) |
| heavy attack (ทำลายการบล็อก) | คลิกกลาง (หรือ R) |
| หลบ (ยกเลิกท่าง้างได้) | Shift ซ้าย หรือ Space |
| หยุดเกม | Esc |
| ซ่อน HUD / คำแนะนำ | H / F1 |

## บันทึกผลแมตช์

ทุกแมตช์เขียนบันทึกลง `MatchLogs/<run_id>/` โฟลเดอร์ [MatchLogs](MatchLogs/) อยู่ใน git และเก็บทุกแมตช์ของกติกาปัจจุบัน (v42: 10 ชุด 52 แมตช์) หลัง clone เปิดดู replay ได้ทันทีจากเมนู **Replays** ความหมายของทุกคอลัมน์อยู่ใน [MatchLogs/README.md](MatchLogs/README.md)

การประเมินผลรันแบบไม่มีภาพจาก Windows Player (build ด้วยเมนู **ArenaRL > Build Windows Player** ได้ไฟล์ `Builds/Arena/ArenaRL.exe`)

```powershell
.\ArenaRL.exe -batchmode -nographics -brainA FSM -brainB BTWR -matches 40 -seed 1 -timeScale 50 -runId test_FSM_BTWR -logFile test.log
```

## โครงสร้าง

| โฟลเดอร์ | เนื้อหา |
|---|---|
| `Assets/ArenaRL/Scripts/Core` | กติกาเกมและตัวละคร |
| `Assets/ArenaRL/Scripts/Brains` | บอส FSM, BT, BT-WR, Random และผู้เล่น |
| `Assets/ArenaRL/Scripts/Match` | การจัดแมตช์ บันทึกผล และ replay |
| `Assets/ArenaRL/Scripts/RL` | ส่วนเชื่อม ML-Agents |
| `Assets/ArenaRL/Scripts/View`, `Art`, `UI` | ภาพ เสียง กล้อง และเมนู (ใช้ตอนคนเล่นเท่านั้น ไม่มีผลกับผลแมตช์) |
| `ArtSource/` | ต้นฉบับ Blender และสคริปต์สร้างโมเดล รอบล่าสุดคือ `Ronin2/Ronin2_r11.blend` ([R11.md](ArtSource/Ronin2/R11.md)) |
| `MatchLogs/` | บันทึกผลแมตช์ของกติกาปัจจุบัน |

## ที่มาของภาพและเสียง

ไฟล์จากภายนอกทั้งหมดเป็น CC0 ส่วนที่เหลือทำขึ้นสำหรับโครงงานนี้ รายละเอียดอยู่ใน

- โครงกระดูกและท่าทาง: Quaternius "Universal Animation Library" 1 และ 2 ดู [Art/Ronin/LICENSE.txt](Assets/ArenaRL/Art/Ronin/LICENSE.txt)
- ตัวละคร R11: ศีรษะตั้งต้นจาก Blender Studio "Human Base Meshes" ดู [Hanae.md](ArtSource/Ronin2/Hanae.md) และ [R11.md](ArtSource/Ronin2/R11.md)
- พื้นป่าและพืช: Poly Haven ดู [R11.md](ArtSource/Ronin2/R11.md)
- เสียง: Kenney และ OpenGameArt ดู [Art/Audio/LICENSE.txt](Assets/ArenaRL/Art/Audio/LICENSE.txt) และ [Recorded/SOURCES.txt](Assets/ArenaRL/Art/Audio/Recorded/SOURCES.txt)

โค้ดและงานภาพบางส่วนทำโดยใช้ AI ช่วย (Claude Code และ Codex) ซึ่งระบุไว้ในรายงานโครงงาน
