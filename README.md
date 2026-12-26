# RL Boss Game (ArenaRL)

เกมต่อสู้ดาบ 1 ต่อ 1 ใน Unity ของโครงงานวิทยาการคอมพิวเตอร์ 01418499 มหาวิทยาลัยเกษตรศาสตร์ ใช้ทดสอบบอสที่เทรนด้วย self-play PPO (Unity ML-Agents) เทียบกับบอสที่เขียนด้วยมือ ตอนนี้มีบอส FSM, BT, BT-WR (behavior tree ที่สุ่มท่าแบบถ่วงน้ำหนัก) และ Random กับผู้เล่นสคริปต์ที่ใช้ท่าเดียวซ้ำๆ 4 แบบ (Rush, Turtle-counter, Hit-and-run, Dodge-bait) ส่วนบอส RL ยังไม่ได้เทรน กติกาเป็นเวอร์ชัน v42 และตัวละครเป็นรอบ R12

## เปิดเกมบนเครื่องที่มี Windows Player แล้ว

ดับเบิลคลิก **`Play.cmd`** ในโฟลเดอร์นี้เพื่อเปิดเกม หรือเข้า `Builds/Arena/ArenaRL.exe` โดยตรง ไฟล์เปิดเกมจะตั้งโฟลเดอร์ทำงานให้ตรงกับตัวเกมเพื่อให้ใช้รีเพลย์ชุดเดิมได้ ถ้าต้องการคัดลอกเกม ให้คัดลอกโฟลเดอร์ `Builds/Arena` ทั้งชุดเพราะไฟล์ข้อมูลและไลบรารีต้องอยู่ข้างไฟล์เกม เก็บ `MatchLogs` แยกไว้ถ้ามีบันทึกส่วนตัว

โฟลเดอร์ด้านนอกเป็นโปรเจกต์ Unity สำหรับพัฒนา `Assets` เก็บสิ่งที่ใช้ในเกม `ArtSource` เก็บต้นฉบับที่ยังแก้ไขได้ ส่วน `Library` เป็นแคชของ Unity เมื่อ clone โปรเจกต์ใหม่ให้สร้าง Windows Player ใน Unity ด้วยเมนู **ArenaRL > Build Windows Player** ก่อนใช้ `Play.cmd`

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

ในเมนูหลัก ลากบนตัวละครเพื่อหมุนกล้อง เลื่อนล้อเมาส์เพื่อซูม และดับเบิลคลิกเพื่อกลับมุมเริ่มต้น กด **View outfit** เพื่อดูเกราะทั้งตัว หรือ **Portrait** เพื่อดูใบหน้า เลือกคุณภาพภาพได้ใน **Graphics**

## บันทึกผลแมตช์

เปิด **Play → Replays** ใน Editor เพื่อดู [ตัวอย่าง 10 คู่ของ v42](MatchLogs/README.md) มีผู้เล่นเจอบอต 4 คู่และบอตต่างชนิดกัน 6 คู่ คู่ละหนึ่งแมตช์ [examples.csv](MatchLogs/examples.csv) เป็นสารบัญตัวอย่าง เมื่อเปิด **Match Logs** เกมบันทึกรอบใหม่และ `index.csv` ไว้ในเครื่อง ดูวิธีทดสอบรีเพลย์และความหมายของแต่ละคอลัมน์ใน [คู่มือบันทึกผล](MatchLogs/README.md)

การประเมินผลรันแบบไม่มีภาพจาก Windows Player (build ด้วยเมนู **ArenaRL > Build Windows Player** ได้ไฟล์ `Builds/Arena/ArenaRL.exe`) รันคำสั่งต่อไปนี้จากโฟลเดอร์ที่มีไฟล์เกม

```powershell
.\ArenaRL.exe -batchmode -nographics -brainA FSM -brainB BTWR -matches 40 -seed 1 -timeScale 50 -runId test_FSM_BTWR -logFile test.log
```

## โครงสร้าง

| โฟลเดอร์ | เนื้อหา |
|---|---|
| `Assets/ArenaRL/Scripts/Core` | กติกาเกมและตัวละคร |
| `Assets/ArenaRL/Scripts/Brains` | บอส FSM, BT, BT-WR, Random ผู้เล่นสคริปต์ 4 แบบ และผู้เล่น |
| `Assets/ArenaRL/Scripts/Match` | การจัดแมตช์ บันทึกผล และ replay |
| `Assets/ArenaRL/Scripts/RL` | ส่วนเชื่อม ML-Agents |
| `Assets/ArenaRL/Scripts/View`, `Art`, `UI` | ภาพ เสียง กล้อง และเมนู (ใช้ตอนคนเล่นเท่านั้น ไม่มีผลกับผลแมตช์) |
| `ArtSource/` | ต้นฉบับ Blender และสคริปต์สร้างโมเดล รอบล่าสุดคือ `Ronin2/Ronin2_r12.blend` ([R12.md](ArtSource/Ronin2/R12.md)) |
| `MatchLogs/` | ตัวอย่างรีเพลย์ v42 จำนวน 10 คู่ |
| `Tools/Test-ReplayExamples.ps1` | ตรวจสารบัญและจำลองตัวอย่างซ้ำจาก Windows Player |

## ที่มาของภาพและเสียง

ดูที่มาของไฟล์และเงื่อนไขการใช้งานแยกตามส่วนได้จากรายการต่อไปนี้

- โครงกระดูกและท่าทาง: Quaternius "Universal Animation Library" 1 และ 2 ดู [Art/Ronin/LICENSE.txt](Assets/ArenaRL/Art/Ronin/LICENSE.txt)
- ตัวละคร R12 ใช้ศีรษะตั้งต้นจาก Blender Studio "Human Base Meshes" ดู [Hanae.md](ArtSource/Ronin2/Hanae.md) และ [R12.md](ArtSource/Ronin2/R12.md)
- พื้นป่าและพืช: Poly Haven ดู [R11.md](ArtSource/Ronin2/R11.md)
- เสียง: Kenney และ OpenGameArt ดู [Art/Audio/LICENSE.txt](Assets/ArenaRL/Art/Audio/LICENSE.txt) และ [Recorded/SOURCES.txt](Assets/ArenaRL/Art/Audio/Recorded/SOURCES.txt) รวมถึง [เสียงปะทะ R12](Assets/ArenaRL/Art/Audio/Field/SOURCES.txt)

โค้ดและงานภาพบางส่วนทำโดยใช้ AI ช่วย (Claude Code และ Codex) ซึ่งระบุไว้ในรายงานโครงงาน
