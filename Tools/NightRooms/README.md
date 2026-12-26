# 밤 방 네 곳 물건 (폐기 물품 칸, 냉장 칸, 면회실, 정비실)

- `props.py` 물건 만들기, 재질 값(게임의 `RoomLayoutBuilder.CreateMaterials`와 같은 이름과 값), 미리보기용 벽
- `rooms.py` 방마다 물건 배치
- `export.py` 게임용 FBX 내보내기 → `Assets/RobotPretend/Art/Models/NightRooms`
- `preview.py <방> <out.png>` Blender 미리보기

모양은 모서리를 한 번 깎은 상자와 각기둥만 쓴다. 새 재질, 윤곽선, 거미줄은 쓰지 않는다 (은률 님).
큰 물건을 옮기면 `Tools/Rooms/rooms_gen.py`의 Invisible 상자(부딪히는 자리)도 같이 옮기고 `rooms_gen.py`를 다시 돌린다.
