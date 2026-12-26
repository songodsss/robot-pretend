#!/usr/bin/env python3
"""영어 번역 검사: 게임에 나오는 한국어 문장 가운데 Resources/Lang/en.txt에 없는 것을 찾는다.
python3 Tools/check_lang.py  → 빠진 것이 있으면 종료 코드 1.

보는 곳: Scripts의 모든 문자열, 씬을 만드는 Editor 코드의 글자판과 단서, Data/Rooms/rooms.json의 방 이름과 글자판.
en.txt 자체의 실수(자리 {0} 개수, 색 태그, 줄 수가 다름)도 같이 본다."""
import glob, json, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BASE = os.path.join(ROOT, "Assets", "RobotPretend")
HANGUL = re.compile("[가-힣]")

# 화면에 그대로 나오지 않는 글 (암호 정답, 날짜 모양, 조각으로 이어 붙여 en.txt에 완성된 문장으로 있는 것)
IGNORE = {
    "(톡",  # 두드리는 소리로 시작하는 줄인지 보는 코드
    "내 목소리 ·",  # 목소리 파일을 찾을 때 떼어 내는 앞머리
    "의 문자 · ", "의 문자 ·",  # 쿠키에서 문자 줄을 더 오래 띄우려고 찾는 글
    "작업 로봇 ·", "이거. ...다 식었겠다.", "창구 직원 · 다 됐습니다. 환영합니다.",  # 목소리 파일만 찾는 글 (자막에는 안 나온다)
    "일팔공공", "꼬마야꼬마야뒤를돌아라", "꼭꼭숨어라머리카락보일라", "준비땅", "오늘도수고많으십니다",
    "M월 d일 HH:mm", "{0} {1}곳을", "모두", "{0}초 안에 함께", "켜면 {0} ({1}/{2})",
}
# 언어 고르기 화면(두 언어를 같이 적음)과 개발용 화면
SKIP_FILES = {"RoomTour.cs", "ArtPass.cs", "SignBoards.cs", "Lang.cs", "LangTable.cs"}
IGNORE |= {
    "> 언어를 선택하십시오 / SELECT LANGUAGE", "언어 ·", "한국어", "Language: 한국어", "한국어로 바꾸기", "자막 · 메뉴 · 글자판",
    "나중에 메뉴의 Language에서 바꿀 수 있어요.\nYou can change this later under Language in the menu.",
}
# Editor 코드 앞부분은 Unity 메뉴와 대화창 (게임에 안 나옴)
EDITOR_FROM_LINE = {"RoomLayoutBuilder.cs": 300, "PrototypeSceneBuilder.cs": 300, "PrototypeSceneBuilder.World.cs": 1}


def literals(src):
    """코드의 문자열을 (위치, 글)로. $"" 속 자리는 {0} {1}로 바꾸고, 그 안의 문자열도 따로 꺼낸다."""
    i=0;n=len(src);out=[]
    while i<n:
        if src.startswith('//',i): i=src.find('\n',i); i=n if i<0 else i; continue
        if src.startswith('/*',i): i=src.find('*/',i)+2; continue
        if src[i]=="'":
            m=re.match(r"'(\\.[^']*|[^'\\])'",src[i:i+12])
            if m: i+=m.end(); continue
        m=re.match(r'(\$@|@\$|\$|@)?"',src[i:i+3])
        if not m: i+=1; continue
        p=m.group(1) or ''; j=i+m.end(); buf='';hole=0
        while j<n:
            c=src[j]
            if '@' in p and src.startswith('""',j): buf+='"'; j+=2; continue
            if '@' not in p and c=='\\':
                e=src[j+1]; 
                if e=='u': buf+=chr(int(src[j+2:j+6],16)); j+=6; continue
                buf+={'n':'\n','t':'\t','r':'\r','0':'\0'}.get(e,e); j+=2; continue
            if '$' in p and src.startswith('{{',j): buf+='{'; j+=2; continue
            if '$' in p and src.startswith('}}',j): buf+='}'; j+=2; continue
            if '$' in p and c=='{':
                d=0;k=j
                while True:
                    if src[k]=='"':
                        # skip nested literal
                        s=literal_end(src,k); k=s; continue
                    if src[k] in '{(': d+=1
                    if src[k] in '})': d-=1
                    if d==0: break
                    k+=1
                out+= [(j + a, b) for a, b in literals(src[j+1:k])]
                buf+='{%d}'%hole; hole+=1; j=k+1; continue
            if c=='"': break
            buf+=c; j+=1
        out.append((i, buf)); i=j+1
    return out
def literal_end(src,k):
    # k at a quote (maybe preceded by $)
    dollar=src[k-1]=='$'; j=k+1
    while src[j]!='"':
        if src[j]=='\\': j+=2; continue
        if dollar and src[j]=='{':
            d=0
            while True:
                if src[j]=='"': j=literal_end(src,j); continue
                if src[j]=='{': d+=1
                if src[j]=='}': d-=1
                if d==0: break
                j+=1
        j+=1
    return j+1
def dev_only(src,pos):
    a=src.rfind('\n',0,pos); line=src[a+1:pos]
    return bool(re.search(r'\[(Tooltip|Header|MenuItem|ContextMenu)\(|Debug\.Log|new System\.\w*Exception',line))


def table():
    out, bad = {}, []
    for n, line in enumerate(open(os.path.join(BASE, "Resources", "Lang", "en.txt"), encoding="utf-8"), 1):
        line = line.rstrip("\r\n")
        if not line or line.startswith("# "): continue
        if line.count("\t") != 1: bad.append((n, "탭이 하나가 아님", line)); continue
        ko, en = line.replace(":d}", "}").split("\t")
        tags = r"</?[a-z]+[^>]*>"
        if set(re.findall(r"\{\d+\}", ko)) != set(re.findall(r"\{\d+\}", en)): bad.append((n, "{0} 자리가 다름", line))
        if re.findall(tags, ko) != re.findall(tags, en): bad.append((n, "색 태그가 다름", line))
        if ko.count("\\n") != en.count("\\n"): bad.append((n, "줄 수가 다름", line))
        if HANGUL.search(en): bad.append((n, "영어 쪽에 한글", line))
        out[ko.replace("\\n", "\n")] = en
    return out, bad


def main():
    known, bad = table()
    missing = {}

    def check(text, where):
        key = text.strip(" \n").replace("{이름}", "{0}")
        if HANGUL.search(key) and key not in known and key not in IGNORE: missing.setdefault(key, where)

    for path in sorted(glob.glob(os.path.join(BASE, "Scripts", "**", "*.cs"), recursive=True) + glob.glob(os.path.join(BASE, "Editor", "*.cs"))):
        name = os.path.basename(path)
        editor = os.sep + "Editor" + os.sep in path
        if name in SKIP_FILES or (editor and name not in EDITOR_FROM_LINE): continue
        src = open(path, encoding="utf-8-sig").read()
        for pos, text in literals(src):
            line = src.count("\n", 0, pos) + 1
            if editor and line < EDITOR_FROM_LINE[name]: continue
            if not dev_only(src, pos): check(text, f"{name}:{line}")

    def rooms(x):
        if isinstance(x, dict):
            check(str(x.get("name") or ""), "rooms.json")
            if x.get("label") and "sign" in (x.get("t"), x.get("type"), x.get("kind")): check(x["label"], "rooms.json")
            for v in x.values(): rooms(v)
        elif isinstance(x, list):
            for v in x: rooms(v)
    rooms(json.load(open(os.path.join(BASE, "Data", "Rooms", "rooms.json"), encoding="utf-8-sig")))

    for n, why, line in bad: print(f"en.txt:{n}  {why}: {line}")
    for key, where in missing.items(): print(f"번역 없음  {where}  " + key.replace("\n", "\\n"))
    print(f"번역 {len(known)}개, 빠진 것 {len(missing)}개, 고칠 줄 {len(bad)}개")
    return 1 if missing or bad else 0


if __name__ == "__main__":
    sys.exit(main())
