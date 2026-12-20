# 아트 패스 (팩 모델로 회색 상자 공간 꾸미기)

- 팩: `Assets/RobotPretend/Art/Packs/` (둘 다 CC0, 상업용 가능, 출처 표기 필요 없음)
  - `Kenney_Factory/`: Kenney Factory Kit 3.0. `Textures/colormap_robotpretend.png` = 우리 색(머스터드, 오프화이트, 강철)으로 바꾼 색표
  - `Quaternius_SciFi/`: Quaternius Modular Sci-Fi MegaKit (무료판, Unity용 FBX). ORM 텍스처는 뺐다
- 배치: `ch1_hall.py` → `Assets/RobotPretend/Data/ArtPass/ch1_hall.json` (Unity 좌표)
- Unity: `Editor/ArtPass.cs`가 씬 만들기(메뉴 1) 때 상자 겉모습을 끄고(충돌체 유지) 팩 모델을 놓고 조명을 다시 맞춘다
- 미리보기: `python3 preview_blender.py -- ../../Assets/RobotPretend/Data/ArtPass/ch1_hall.json out.png '[[[-5,1.6,-2.2],[8,1.4,1]]]' 32`
- 새 모델을 쓰면 `measure_blender.py -- ids.json sizes.json`으로 크기를 다시 잰다
