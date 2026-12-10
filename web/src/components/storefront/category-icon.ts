import {
  BatteryCharging,
  Cable,
  Camera,
  CircuitBoard,
  Cpu,
  Fan,
  Gamepad2,
  HardDrive,
  Headphones,
  Keyboard,
  Laptop,
  Layers,
  Monitor,
  Mouse,
  Package,
  Printer,
  Wifi,
  type LucideIcon,
} from 'lucide-react';

/** Select a familiar icon from the category's actual name/slug without inventing category data. */
export function getCategoryIcon(name: string, slug: string): LucideIcon {
  const identity = `${name} ${slug}`.toLowerCase();

  if (/(laptop|notebook|لابتوب|حاسوب محمول|كمبيوتر محمول)/i.test(identity)) return Laptop;
  if (/(pc components|computer components|computer parts|مكونات الكمبيوتر|قطع الكمبيوتر)/i.test(identity)) return CircuitBoard;
  if (
    /(desktop|pc build|pc case|\bpc\b|كمبيوتر مكتبي|أجهزة مكتبية|جهاز مكتبي)/i.test(identity)
  ) {
    return Monitor;
  }
  if (/(processor|\bcpu\b|معالج|المعالجات)/i.test(identity)) return Cpu;
  if (
    /(graphics|\bgpu\b|video card|كرت شاشة|كروت الشاشة|كروت شاشة|بطاقة رسومية|بطاقات الشاشة|كرت رسومات)/i.test(identity)
  ) {
    return CircuitBoard;
  }
  if (/(motherboard|mainboard|لوحة أم|لوحات أم|لوحات ام|اللوحة الام)/i.test(identity)) {
    return CircuitBoard;
  }
  if (/(ram|memory|ذاكرة|الذاكرة)/i.test(identity)) return Layers;
  if (/(storage|\bssd\b|\bhdd\b|تخزين|وحدات تخزين)/i.test(identity)) return HardDrive;
  if (/(cooling|cooler|fan|تبريد|مراوح)/i.test(identity)) return Fan;
  if (/(monitor|display|screen|شاشة|شاشات)/i.test(identity)) return Monitor;
  if (/(keyboard|لوحة مفاتيح|لوحات مفاتيح)/i.test(identity)) return Keyboard;
  if (/(mouse|مؤشر|فأرة|ماوس)/i.test(identity)) return Mouse;
  if (/(headphone|headset|audio|speaker|سماعات|صوتيات)/i.test(identity)) return Headphones;
  if (/(network|router|wi-?fi|شبكة|شبكات|راوتر)/i.test(identity)) return Wifi;
  if (/(printer|scanner|طابعة|طابعات|ماسح)/i.test(identity)) return Printer;
  if (/(camera|webcam|كاميرا|كاميرات)/i.test(identity)) return Camera;
  if (/(cable|adapter|hub|كابل|كيبل|محول|وصلات)/i.test(identity)) return Cable;
  if (/(gaming|gamepad|controller|ألعاب|العاب|يد تحكم)/i.test(identity)) return Gamepad2;
  if (/(power|battery|ups|طاقة|بطارية|مزود طاقة)/i.test(identity)) return BatteryCharging;

  return Package;
}
