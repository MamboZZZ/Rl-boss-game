# Arena RL • Unity Player v42 • Ronin R8

[ภาพมุมผู้เล่น](player.png) · [จังหวะหยุดและหลบ R7 กับ R8](stops.png) · [ตารางผลตรวจ](checks.csv) · [ทดสอบการเลือกบอต](selection.csv)

| ตรวจอะไร | จำนวน | ผล |
|---|---:|---|
| v42 ก่อนและหลังเปลี่ยนภาพ | 280 แมตช์ / 109,140 การตัดสินใจ | SHA-256 ของ CSV ตรงกันทั้ง 14 ไฟล์ |
| เปิดภาพ D3D11 เทียบ headless | 28 แมตช์ / 11,204 การตัดสินใจ | ตรงกันทั้ง 14 ไฟล์ |
| รีเพลย์ | 7 คู่ต่อชุด | ผลตรงกับล็อกทุกแมตช์ |

ทดสอบบน Windows ด้วย Unity 6000.3.29f1 กติกา v42 และ seed เริ่มต้น 1 ทุกคู่ รัน 40 แมตช์ต่อคู่ในชุดหลัก และ 4 แมตช์ต่อคู่ในชุดตรวจภาพ ผลชุดสั้นแยกจากชุดหลัก ห้ามบวกจำนวนแมตช์เข้าด้วยกันเพื่อสรุปความเก่งของบอต

ใน [matches](matches/) มีตารางผลจริงของชุดหลักทั้ง 7 คู่ ชื่อไฟล์ตรงกับ pair ใน checks.csv เก็บผลรวมและแฮชของ decisions.csv แทนไฟล์ขนาดใหญ่ [ตัวอย่างการตัดสินใจ](example-decisions.csv) เป็นแมตช์แรกของ FSM กับ BT-WR เท่านั้น ค่า SHA-256 ใน checks.csv ใช้กับ CSV ต้นฉบับที่ Player เขียน ก่อน Git แปลงบรรทัด

การทดสอบเลือกบอตผ่าน GameSetup ตรวจผู้เล่นทั้งสองฝั่งและบอตชนิดเดียวกันสำหรับ FSM, BT, BT-WR และ Random รวม 12 การตั้งค่า หากยังไม่มีไฟล์โมเดล ONNX จะเลือก RL self-play และ RL-[50] ไม่ได้

## รันซ้ำใน PowerShell

เปิด Arena.unity ใน Assets/ArenaRL/Scenes ด้วย Unity เวอร์ชันข้างต้น แล้วสร้าง Windows Player ผ่าน ArenaRL.EditorTools.ArenaBuild.BuildWindows หรือใช้ Windows Player ที่มีอยู่ จากโฟลเดอร์ที่มี ArenaRL.exe รันคำสั่งต่อไปนี้และอ่านผลใน MatchLogs ตาม run ID ที่สร้างใหม่

~~~powershell
$id = 'check_' + (Get-Date -Format yyyyMMdd_HHmmss)
& .\ArenaRL.exe -batchmode -nographics -brainA FSM -brainB BTWR -matches 40 -seed 1 -timeScale 50 -runId $id -logFile "$pwd\$id.log" | Out-Null
& .\ArenaRL.exe -batchmode -nographics -replayCheck $id -logFile "$pwd\$id-replay.log" | Out-Null
~~~

เปลี่ยนชื่อบอตตามคู่ในตาราง โดยใช้ BTWR เป็นอาร์กิวเมนต์สำหรับ BT-WR การตรวจแบบมีภาพใช้ 4 แมตช์และแทนที่ -batchmode -nographics ด้วย -force-d3d11 -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 เก็บผลแต่ละรอบด้วย run ID ใหม่เสมอ

ไฟล์ .blend, .fbx และพื้นผิวใช้ Git LFS เปิดต้นฉบับจาก ArtSource/Ronin2/Ronin2_r8.blend หากย้ายเครื่องให้ใช้ File > External Data > Find Missing Files ที่ Assets/ArenaRL/Art/Ronin/Textures สำหรับ Skin ทั้งสามภาพ ภาพที่เหลือของชุด R8 ฝังในต้นฉบับแล้ว สามารถสร้างต้นทาง R7 สำหรับสคริปต์ r8.py ได้จาก Ronin2_r6.blend และ tools/r7.py ในสำเนาแยก

