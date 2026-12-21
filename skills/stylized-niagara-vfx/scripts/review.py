"""Create a portable fixed-registration viewer and motion measurements from a local clip."""
import argparse, base64, json, math
from pathlib import Path
import cv2
import numpy as np

def image_url(img):
    ok, data = cv2.imencode(".webp", img, [cv2.IMWRITE_WEBP_QUALITY, 93])
    if not ok:
        raise RuntimeError("OpenCV needs WebP support")
    return "data:image/webp;base64," + base64.b64encode(data).decode("ascii")

def run():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("art", type=Path)
    p.add_argument("clip", type=Path)
    p.add_argument("output", type=Path)
    for key in ("art-anchor", "film-anchor"):
        p.add_argument("--"+key, nargs=3, type=float, required=True, metavar=("X","Y","LENGTH"))
    p.add_argument("--start", type=int, default=0, help="Zero-based first decoded frame")
    p.add_argument("--count", type=int, default=48)
    p.add_argument("--key", type=int, default=0, help="Relative to the first frame of this selection")
    p.add_argument("--crop", type=int, nargs=4, metavar=("X","Y","W","H"), help="Film pixels")
    p.add_argument("--width", type=int, default=800, help="Maximum review width per panel")
    a = p.parse_args()
    dest = a.output
    if dest.suffix.lower() != ".html" or dest.exists() or dest.with_suffix(".json").exists():
        p.error("Use a fresh .html filename. Both HTML and JSON will be written.")
    if a.start < 0 or not 0 <= a.key < a.count <= 360 or not 32 <= a.width <= 1920:
        p.error("Invalid first frame, key frame, count (1–360) or review width (32–1920)")
    ax, ay, al = a.art_anchor
    fx, fy, fl = a.film_anchor
    if min(al,fl) <= 0 or not all(map(math.isfinite, a.art_anchor + a.film_anchor)):
        p.error("Use finite coordinates and positive lengths")
    ref = cv2.imdecode(np.fromfile(a.art, np.uint8), cv2.IMREAD_COLOR)
    if ref is None:
        p.error("Cannot decode the art. Supply a flattened image.")
    cv2.setNumThreads(2)
    cap = cv2.VideoCapture(str(a.clip))
    if not cap.isOpened():
        p.error("Cannot read the clip")
    fps = cap.get(cv2.CAP_PROP_FPS)
    if not (math.isfinite(fps) and fps > 0):
        p.error("Clip has no valid frame rate")
    for _ in range(a.start):
        if not cap.grab():
            p.error("First requested frame is outside this clip")
    ok, frame = cap.read()
    if not ok:
        p.error("Missing first frame")
    h,w = frame.shape[:2]
    x,y,cw,ch = a.crop or [0,0,w,h]
    if min(cw,ch)<1 or min(x,y)<0 or x+cw>w or y+ch>h:
        p.error("Crop outside the film")
    scale = fl/al
    mat = np.float64([[scale,0,fx-ax*scale-x],[0,scale,fy-ay*scale-y]])
    fixed = cv2.warpAffine(ref, mat, (cw,ch), flags=cv2.INTER_LINEAR)
    valid = cv2.warpAffine(np.ones(ref.shape[:2],np.uint8), mat, (cw,ch), flags=cv2.INTER_NEAREST)>0
    if not valid.any():
        p.error("No part of the art overlaps the selected crop")
    fixed[~valid]=(49,42,37)
    outw = min(cw,a.width)
    outh = max(1,round(ch*outw/cw))
    def pack(img):
        return image_url(cv2.resize(img,(outw,outh),interpolation=cv2.INTER_AREA))
    def stats(img):
        hsv=cv2.cvtColor(img,cv2.COLOR_BGR2HSV)
        hv=hsv[valid]
        return dict(value_p10_50_90=np.round(np.percentile(hv[:,2],[10,50,90]),2).tolist(),
                    vivid_pct=round(float(((hv[:,1]>=90)&(hv[:,2]>=110)).mean())*100,3),
                    bright_pct=round(float((hv[:,2]>=235).mean())*100,3))
    images, rows, prev = [],[],None
    for i in range(a.count):
        if i:
            ok, frame=cap.read()
            if not ok or frame.shape[:2]!=(h,w):
                p.error(f"Missing or resized frame {a.start+i}")
        sample=frame[y:y+ch,x:x+cw].copy()
        row=dict(frame=a.start+i,seconds=round((a.start+i)/fps,6),**stats(sample))
        if prev is not None:
            diff=cv2.absdiff(sample,prev)
            row.update(exact_repeat=not bool(diff.any()),changed_8_pct=round(float((diff.max(2)>8).mean())*100,4))
        prev=sample
        images.append(pack(sample))
        rows.append(row)
    cap.release()
    report=dict(source=a.clip.name,concept=a.art.name,decoded_size=[w,h],fps=fps,first=a.start,
                key=a.start+a.key,crop=[x,y,cw,ch],viewer_size=[outw,outh],art_to_crop=mat.tolist(),
                valid_pct=round(100*float(valid.mean()),3),reference=stats(fixed),samples=rows)
    data=dict(fps=fps,key=a.key,start=a.start,width=outw,height=outh,ref=pack(fixed),frames=images)
    template=Path(__file__).with_name("viewer.html").read_text(encoding="utf-8")
    dest.parent.mkdir(parents=True,exist_ok=True)
    dest.write_text(template.replace("__PAYLOAD__",json.dumps(data,separators=(",",":"))),encoding="utf-8")
    dest.with_suffix(".json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(f"{len(rows)} frames, {w}x{h} decoded, {fps:.3f} fps, {sum(r.get('exact_repeat',False) for r in rows)} exact repeat pairs")
if __name__=="__main__":
    run()
