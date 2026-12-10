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


def make_panels():
    panels = [
        ("thyroid-panel.png", "Thyroid Panel", "Isha Nair / RR-1003", [
            ("TSH", "2.14", "mIU/L", "0.40 - 4.20"),
            ("Free T4", "1.23", "ng/dL", "0.80 - 1.80"),
            ("Free T3", "3.1", "pg/mL", "2.3 - 4.2"),
        ]),
        ("lipid-panel.png", "Lipid Panel", "Kabir Shah / RR-1004", [
            ("Total cholesterol", "182", "mg/dL", "120 - 199"),
            ("HDL cholesterol", "54", "mg/dL", "40 - 75"),
            ("LDL cholesterol", "106", "mg/dL", "50 - 129"),
            ("Triglycerides", "110", "mg/dL", "40 - 149"),
        ]),
        ("glucose-a1c.png", "Glucose and HbA1c", "Meera Sen / RR-1005", [
            ("Fasting glucose", "94", "mg/dL", "70 - 99"),
            ("Glycated hemoglobin", "5.4", "%", "4.0 - 5.6"),
        ]),
    ]
    for filename, title, patient, rows in panels:
        image = Image.new("RGB", (1250, 900), "#ffffff")
        draw = ImageDraw.Draw(image)
        draw.rectangle((0, 0, 1250, 20), fill="#146566")
        draw.text((88, 75), "CEDAR LABORATORY", font=font(36, True), fill="#17293e")
        draw.text((88, 133), "SYNTHETIC TRAINING FIXTURE", font=font(20, True), fill="#146566")
        draw.text((88, 220), title, font=font(44, True), fill="#17293e")
        draw.text((88, 303), f"Patient: {patient}", font=font(27), fill="#17293e")
        draw.text((88, 351), "Report date: 2026-08-26", font=font(27, mono=True), fill="#17293e")
        draw.rectangle((76, 427, 1174, 478), fill="#eaf4f3")
        row_font = font(30, mono=True)
        header = f"{'TEST':<21} {'VALUE':<7} {'UNIT':<8} PRINTED RANGE"
        draw.text((88, 437), header, font=row_font, fill="#146566")
        for index, (name, value, unit, interval) in enumerate(rows):
            y = 502 + index * 56
            draw.text((88, y), f"{name:<21} {value:<7} {unit:<8} {interval}", font=row_font, fill="#17293e")
            draw.line((88, y + 42, 1162, y + 42), fill="#dce7ea")
        draw.text((88, 812), "Demo only. All names and values are synthetic.", font=font(25), fill="#146566")
        image.save(DESTINATION / filename, optimize=True)


if __name__ == "__main__":
    make("northstar-cbc.png")
    make("riverbend-cbc.png", alternate=True)
    make("northstar-obscured.png", obscured=True)
    make_panels()
