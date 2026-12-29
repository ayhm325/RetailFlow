import {
  Armchair,
  Baby,
  BatteryCharging,
  BookOpen,
  Cable,
  Camera,
  CarFront,
  CircuitBoard,
  Cpu,
  Dumbbell,
  Fan,
  Footprints,
  Gamepad2,
  Gem,
  Gpu,
  HardDrive,
  Headphones,
  House,
  Keyboard,
  Laptop,
  MemoryStick,
  Mic,
  Monitor,
  Mouse,
  Package,
  PawPrint,
  PcCase,
  PlugZap,
  Printer,
  Shirt,
  ShoppingBasket,
  Smartphone,
  Sparkles,
  Wifi,
  Zap,
  type LucideIcon,
} from 'lucide-react';

/** Select a familiar icon from the category's actual name/slug without inventing category data. */
export function getCategoryIcon(name: string, slug: string): LucideIcon {
  const identity = `${name} ${slug}`.toLowerCase();

  // Common retail verticals are presentation hints only; category data remains API-owned.
  if (/(shoe|shoes|footwear|sneaker|boots|أحذية|احذية|حذاء|أحذية رياضية)/i.test(identity)) return Footprints;
  if (/(clothing|apparel|fashion|shirts?|dresses?|ملابس|أزياء|ازياء|قمصان|فساتين)/i.test(identity)) return Shirt;
  if (/(grocery|groceries|supermarket|food|produce|بقالة|مواد غذائية|أغذية|اطعمة|أطعمة)/i.test(identity)) return ShoppingBasket;
  if (/(beauty|cosmetic|skincare|makeup|perfume|عناية بالبشرة|تجميل|مكياج|عطور)/i.test(identity)) return Sparkles;
  if (/(toy|toys|baby|kids|ألعاب أطفال|العاب اطفال|ألعاب الرضع|مستلزمات أطفال)/i.test(identity)) return Baby;
  if (/(sport|fitness|gym|رياضة|لياقة|معدات رياضية)/i.test(identity)) return Dumbbell;
  if (/(book|books|stationery|قرطاسية|كتب|دفاتر)/i.test(identity)) return BookOpen;
  if (/(jewelry|jewellery|watches|watch|مجوهرات|جواهر|ساعات)/i.test(identity)) return Gem;
  if (/(automotive|cars?|vehicles?|car parts|سيارات|قطع سيارات|اكسسوارات سيارات)/i.test(identity)) return CarFront;
  if (/(pets?|animals?|حيوانات أليفة|حيوانات اليفة|مستلزمات الحيوانات)/i.test(identity)) return PawPrint;
  if (/(furniture|sofa|couch|أثاث|اثاث|كنب|أريكة)/i.test(identity)) return Armchair;
  if (/(home|living|household|decor|kitchen|منزل|منزلي|ديكور|مطبخ|أدوات منزلية)/i.test(identity)) return House;

  // Electronics and computer categories remain supported without being the default.
  if (/(laptop|notebook|لابتوب|حاسوب محمول|كمبيوتر محمول)/i.test(identity)) return Laptop;
  if (/(cooling|cooler|aio|liquid|fan|تبريد|مبرد|مراوح)/i.test(identity)) return Fan;
  if (/(pc case|cases|chassis|كيس|صندوق كمبيوتر)/i.test(identity)) return PcCase;
  if (/(gaming|gamepad|controller|ألعاب|العاب|يد تحكم)/i.test(identity)) return Gamepad2;
  if (/(phone|tablet|mobile|هاتف|هواتف|جوال|تابلت)/i.test(identity)) return Smartphone;
  if (/(power strip|surge|protector|توصيلة|مشترك كهرباء)/i.test(identity)) return PlugZap;
  if (/(power supply|\bpsu\b|مزود طاقة|باور سبلاي)/i.test(identity)) return Zap;
  if (/(power|battery|ups|طاقة|بطارية)/i.test(identity)) return BatteryCharging;
  if (/(graphics|\bgpu\b|video card|كرت شاشة|كروت الشاشة|كروت شاشة|بطاقة رسومية|بطاقات الشاشة|كرت رسومات)/i.test(identity)) return Gpu;
  if (/(motherboard|mainboard|لوحة أم|لوحات أم|لوحات ام|اللوحة الام)/i.test(identity)) return CircuitBoard;
  if (/(processor|\bcpu\b|معالج|المعالجات)/i.test(identity)) return Cpu;
  if (/(pc components|computer components|computer parts|مكونات الكمبيوتر|قطع الكمبيوتر)/i.test(identity)) return CircuitBoard;
  if (/(desktop|pc build|\bpc\b|كمبيوتر مكتبي|أجهزة مكتبية|جهاز مكتبي)/i.test(identity)) return Monitor;
  if (/(ram|memory|ذاكرة|الذاكرة)/i.test(identity)) return MemoryStick;
  if (/(storage|\bssd\b|\bhdd\b|\bnvme\b|تخزين|وحدات تخزين)/i.test(identity)) return HardDrive;
  if (/(monitor|display|screen|شاشة|شاشات)/i.test(identity)) return Monitor;
  if (/(keyboard|لوحة مفاتيح|لوحات مفاتيح)/i.test(identity)) return Keyboard;
  if (/(mouse|mice|مؤشر|فأرة|ماوس)/i.test(identity)) return Mouse;
  if (/(mic|microphone|مايك|ميكروفون)/i.test(identity)) return Mic;
  if (/(headphone|headset|audio|speaker|سماعات|صوتيات)/i.test(identity)) return Headphones;
  if (/(chair|كراسي|كرسي)/i.test(identity)) return Armchair;
  if (/(network|router|wi-?fi|شبكة|شبكات|راوتر)/i.test(identity)) return Wifi;
  if (/(printer|scanner|طابعة|طابعات|ماسح)/i.test(identity)) return Printer;
  if (/(camera|webcam|كاميرا|كاميرات)/i.test(identity)) return Camera;
  if (/(cable|adapter|hub|كابل|كيبل|محول|وصلات)/i.test(identity)) return Cable;

  return Package;
}
