from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import os

DESTINATION = Path(__file__).parent
WINDOWS_FONTS = Path(os.getenv("WINDIR", "C:/Windows")) / "Fonts"
LINUX_FONTS = Path("/usr/share/fonts/truetype/dejavu")


def font(size, bold=False, mono=False):
    if LINUX_FONTS.is_dir():
        family = "DejaVuSansMono" if mono else "DejaVuSans"
        return ImageFont.truetype(str(LINUX_FONTS / f"{family}{'-Bold' if bold else ''}.ttf"), size)
    family = "consolab.ttf" if mono and bold else "consola.ttf" if mono else "segoeuib.ttf" if bold else "segoeui.ttf"
    return ImageFont.truetype(str(WINDOWS_FONTS / family), size)


LABS = [
    ("WBC", "White Blood Cells", "7.2", "11.8", "K/UL", "4.0 - 11.0"),
    ("RBC", "Red Blood Cells", "4.55", "4.72", "M/UL", "4.20 - 5.90"),
    ("HGB", "Hemoglobin", "13.4", "14.1", "g/dL", "12.0 - 16.0"),
    ("HCT", "Hematocrit", "40.5", "42.4", "%", "36.0 - 48.0"),
    ("MCV", "Mean Corpuscular Volume", "89", "90", "fL", "80 - 100"),
    ("PLT", "Platelets", "252", "278", "K/UL", "150 - 400"),
]


def make(filename, alternate=False, obscured=False):
    image = Image.new("RGB", (1250, 1120), "#ffffff")
    draw = ImageDraw.Draw(image)
    ink, accent, faint = "#17293e", "#146566", "#dce7ea"
    left = 100
    draw.rounded_rectangle((left, 85, 155, 140), radius=12, fill=accent)
    draw.rectangle((123, 97, 131, 129), fill="white")
    draw.rectangle((111, 109, 143, 117), fill="white")
    draw.text((174, 83), "RIVERBEND PATHOLOGY" if alternate else "NORTHSTAR DIAGNOSTICS", font=font(39, True), fill=ink)
    draw.text((175, 140), "SYNTHETIC TRAINING FIXTURE", font=font(21, True), fill=accent)
    draw.line((left, 207, 1150, 207), fill=faint, width=4)
    draw.text((left, 243), "Complete Blood Count", font=font(44, True), fill=ink)
    name, patient_id, date = ("Dev Mehta", "RR-1002", "2026-08-25") if alternate else ("Aanya Rao", "RR-1001", "2026-08-24")
    draw.text((left, 322), f"Patient: {name}  /  {patient_id}", font=font(28), fill=ink)
    draw.text((left, 367), f"Report date: {date}", font=font(28, mono=True), fill=ink)
    draw.rounded_rectangle((left - 10, 444, 1160, 505), radius=7, fill="#eaf4f3")
    row_font = font(31, mono=True)
    title = f"{'TEST':<26} {'VALUE':<7} {'UNIT':<10} PRINTED RANGE" if alternate else f"{'TEST':<8} {'VALUE':<10} {'UNIT':<12} PRINTED RANGE"
    draw.text((left, 457), title, font=row_font, fill=accent)
    for index, (code, name, value, alt_value, unit, interval) in enumerate(LABS):
        y = 524 + index * 59
        if alternate:
            line = f"{name:<26} {alt_value:<7} {unit:<10} {interval}"
        else:
            line = f"{code:<8} {value:<10} {unit:<12} {interval}"
        draw.text((left, y), line, font=row_font, fill=ink)
        if obscured and code == "PLT":
            draw.rectangle((left + 162, y - 2, left + 246, y + 35), fill=ink)
        draw.line((left, y + 45, 1150, y + 45), fill=faint, width=1)
    draw.text((left, 974), "Demo only. All names and values are synthetic.", font=font(25), fill=accent)
    image.save(DESTINATION / filename, optimize=True)


if __name__ == "__main__":
    make("northstar-cbc.png")
    make("riverbend-cbc.png", alternate=True)
    make("northstar-obscured.png", obscured=True)
