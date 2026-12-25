import os
import shutil
import numpy as np
from PIL import Image
from scipy import ndimage


def main():
    os.makedirs("Assets", exist_ok=True)
    os.makedirs("Resources/drawable", exist_ok=True)

    shutil.copy2("file_00000000aa28920a88a07797de2793f4.png", "Assets/dacha_map.png")
    shutil.copy2("file_00000000a2e89210a2349638ae7b5bd9.png", "Assets/app_icon.png")
    shutil.copy2("file_00000000a2e89210a2349638ae7b5bd9.png", "Resources/drawable/app_icon.png")
    shutil.copy2("file_00000000c278920aa871639f902c3988.png", "Assets/storo_logo.png")
    shutil.copy2("file_00000000f4bc921091a8d4a65dc80ced.png", "Assets/loading_bg.png")
    shutil.copy2("Sunny Dacha Morning (1).mp3", "Assets/music.mp3")

    sheet_path = "file_0000000067b49246a9bbde7e4a8c7bf3.png"
    img = Image.open(sheet_path).convert("RGBA")
    arr = np.array(img).astype(np.float32)

    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    dist = np.sqrt((255.0 - r) ** 2 + (255.0 - g) ** 2 + (255.0 - b) ** 2)

    low, high = 18.0, 56.0
    alpha = np.clip((dist - low) / (high - low), 0.0, 1.0)
    orig_a = a / 255.0
    alpha = alpha * orig_a

    safe_a = np.maximum(alpha, 0.08)
    out_r = np.clip((r - (1.0 - alpha) * 255.0) / safe_a, 0, 255)
    out_g = np.clip((g - (1.0 - alpha) * 255.0) / safe_a, 0, 255)
    out_b = np.clip((b - (1.0 - alpha) * 255.0) / safe_a, 0, 255)

    out_rgba = np.stack([out_r, out_g, out_b, alpha * 255.0], axis=-1).astype(np.uint8)
    out_img = Image.fromarray(out_rgba, mode="RGBA")

    mask = out_rgba[..., 3] > 28
    struct = np.ones((15, 15), dtype=bool)
    dilated = ndimage.binary_dilation(mask, structure=struct)
    labeled, _ = ndimage.label(dilated)
    sl = ndimage.find_objects(labeled)

    objects = []
    for s in sl:
        if s is None:
            continue
        y0, y1 = s[0].start, s[0].stop
        x0, x1 = s[1].start, s[1].stop

        sub_mask = mask[y0:y1, x0:x1]
        if sub_mask.sum() < 90:
            continue

        ys, xs = np.where(sub_mask)
        if len(ys) == 0:
            continue

        ty0 = y0 + int(ys.min())
        ty1 = y0 + int(ys.max()) + 1
        tx0 = x0 + int(xs.min())
        tx1 = x0 + int(xs.max()) + 1

        if (ty1 - ty0) * (tx1 - tx0) < 500:
            continue

        objects.append((ty0, ty1, tx0, tx1))

    def merge_boxes(boxes):
        changed = True
        while changed:
            changed = False
            merged = []
            used = [False] * len(boxes)
            for i in range(len(boxes)):
                if used[i]:
                    continue
                y0, y1, x0, x1 = boxes[i]
                for j in range(i + 1, len(boxes)):
                    if used[j]:
                        continue
                    by0, by1, bx0, bx1 = boxes[j]
                    if min(y1, by1) - max(y0, by0) > 0.3 * min(y1 - y0, by1 - by0):
                        if not (x1 + 12 < bx0 or bx1 + 12 < x0):
                            y0 = min(y0, by0)
                            y1 = max(y1, by1)
                            x0 = min(x0, bx0)
                            x1 = max(x1, bx1)
                            used[j] = True
                            changed = True
                merged.append((y0, y1, x0, x1))
            boxes = merged
        return boxes

    objects = merge_boxes(objects)
    if not objects:
        raise RuntimeError("No sprites found on sprite sheet!")

    objects.sort(key=lambda o: ((o[0] + o[1]) / 2.0, (o[2] + o[3]) / 2.0))
    rows = []
    for obj in objects:
        yc = (obj[0] + obj[1]) / 2.0
        placed = False
        for row in rows:
            row_yc = sum((rr[0] + rr[1]) / 2.0 for rr in row) / len(row)
            if abs(yc - row_yc) < img.height * 0.12:
                row.append(obj)
                placed = True
                break
        if not placed:
            rows.append([obj])

    rows.sort(key=lambda row: min(rr[0] for rr in row))
    ordered = []
    for row in rows:
        row.sort(key=lambda o: (o[2] + o[3]) / 2.0)
        ordered.extend(row)

    if len(ordered) != 29:
        ordered = []
        row_counts = [7, 7, 7, 8]
        row_h = img.height / 4.0
        for r_idx, cols in enumerate(row_counts):
            col_w = img.width / float(cols)
            ry0 = int(r_idx * row_h)
            ry1 = int((r_idx + 1) * row_h)
            for c_idx in range(cols):
                cx0 = int(c_idx * col_w)
                cx1 = int((c_idx + 1) * col_w)
                sub_mask = mask[ry0:ry1, cx0:cx1]
                if sub_mask.sum() == 0:
                    ordered.append((ry0, ry1, cx0, cx1))
                    continue
                ys, xs = np.where(sub_mask)
                ordered.append((
                    ry0 + int(ys.min()),
                    ry0 + int(ys.max()) + 1,
                    cx0 + int(xs.min()),
                    cx0 + int(xs.max()) + 1
                ))

    for idx, (y0, y1, x0, x1) in enumerate(ordered):
        pad = 4
        cy0 = max(0, y0 - pad)
        cy1 = min(img.height, y1 + pad)
        cx0 = max(0, x0 - pad)
        cx1 = min(img.width, x1 + pad)
        crop = out_img.crop((cx0, cy0, cx1, cy1))
        crop.save(f"Assets/sprite_{idx}.png")

    print(f"Saved {len(ordered)} sprites to Assets/")


if __name__ == "__main__":
    main()
