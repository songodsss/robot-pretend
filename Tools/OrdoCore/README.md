# 오르도 코어 (챕터 8)

- `python3 build.py`: 몸통 모델 `Art/Models/OrdoCore/ordo_core.fbx`와 녹슨 철판 그림 `CoreSteel.png`를 다시 만든다 (pip `bpy`, `numpy` 필요).
- `python3 build.py preview out.png [asleep|climb|burst|awake] [close|side]`: Unity 없이 모습 미리 보기. 눈과 번개는 흉내만 낸 것이다.
- 눈, 번개, 빛 고리는 `Scripts/World/OrdoCore.cs`와 `Resources/Shaders/OrdoEye.shader`, `OrdoGlow.shader`가 그린다. 눈 자리(EYE)를 옮기면 두 곳을 같이 고친다.
- 방 안의 자리와 충돌체는 `Tools/Rooms/rooms_gen.py`의 `ordo_core()`.
