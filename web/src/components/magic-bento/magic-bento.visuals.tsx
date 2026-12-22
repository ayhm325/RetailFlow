import { useMemo, useRef, useState, type PointerEvent as ReactPointerEvent, type ReactNode } from 'react';
import { HugeiconsIcon } from '@hugeicons/react';
import {
  FigmaIcon,
  FingerPrintIcon,
  GitBranchIcon,
  GithubIcon,
  Key01Icon,
  NotionIcon,
  SlackIcon,
  SparklesIcon,
  Tick02Icon
} from '@hugeicons/core-free-icons';
import {
  BAR_CLASS,
  BARS_CLASS,
  BARS_PLOT_CLASS,
  CARET_CLASS,
  CHART_AREA_CLASS,
  CHART_CLASS,
  CHART_LINE_CLASS,
  COLLAB_CLASS,
  CURSOR_PRIMARY_CLASS,
  CURSOR_SECONDARY_CLASS,
  DOC_TITLE_CLASS,
  DONE_CLASS,
  FIGURE_CLASS,
  FIGURE_NOTE_CLASS,
  FIGURE_VALUE_CLASS,
  FLOW_CLASS,
  FLOW_COPY_CLASS,
  FLOW_GLYPH_CLASS,
  FLOW_HASH_CLASS,
  FLOW_NAME_CLASS,
  FLOW_TRIGGER_CLASS,
  HUB_CLASS,
  HUB_LINKS_CLASS,
  HUB_NODE_CLASS,
  LINE_CLASS,
  LINE_GAP_CLASS,
  LINES_CLASS,
  NAME_PRIMARY_CLASS,
  NAME_SECONDARY_CLASS,
  PACKET_CLASS,
  PENDING_CLASS,
  PLOT_CLASS,
  RAIL_CLASS,
  RAIL_FILL_CLASS,
  SCRUB_CLASS,
  SCRUB_DOT_CLASS,
  SELECTION_CLASS,
  SETTING_CLASS,
  SETTING_LABEL_CLASS,
  SHIELD_CLASS,
  SPINNER_CLASS,
  STATUS_CLASS,
  STEP_CLASS,
  STEP_TIME_CLASS,
  STEPS_CLASS,
  SWITCH_CLASS
} from './magic-bento.styles';
import { clamp, useIsomorphicLayoutEffect, vars } from './magic-bento.types';

const CHART = [3.1, 3.8, 3.5, 4.9, 4.4, 5.8, 5.3, 6.9, 6.5, 8.2, 9.4, 12.4];

const curve = (values: number[], width: number, height: number) => {
  const top = 6;
  const bottom = 2;
  const low = Math.min(...values) * 0.7;
  const high = Math.max(...values);
  const points: number[][] = values.map((value, index) => [
    (index / (values.length - 1)) * width,
    top + (1 - (value - low) / (high - low)) * (height - top - bottom)
  ]);
  const count = points.length;
  const slopes: number[] = [];
  for (let i = 0; i < count - 1; i++) {
    slopes.push((points[i + 1][1] - points[i][1]) / (points[i + 1][0] - points[i][0]));
  }
  const tangents = points.map((_, i) => {
    if (i === 0) return slopes[0];
    if (i === count - 1) return slopes[count - 2];
    return slopes[i - 1] * slopes[i] > 0 ? (slopes[i - 1] + slopes[i]) / 2 : 0;
  });
  for (let i = 0; i < count - 1; i++) {
    if (slopes[i] === 0) {
      tangents[i] = 0;
      tangents[i + 1] = 0;
      continue;
    }
    const a = tangents[i] / slopes[i];
    const b = tangents[i + 1] / slopes[i];
    const length = a * a + b * b;
    if (length > 9) {
      const scale = 3 / Math.sqrt(length);
      tangents[i] = scale * a * slopes[i];
      tangents[i + 1] = scale * b * slopes[i];
    }
  }
  let line = `M${points[0][0].toFixed(2)},${points[0][1].toFixed(2)}`;
  const samples: number[][] = [];
  for (let i = 0; i < count - 1; i++) {
    const [x0, y0] = points[i];
    const [x1, y1] = points[i + 1];
    const third = (x1 - x0) / 3;
    const c1 = [x0 + third, y0 + tangents[i] * third];
    const c2 = [x1 - third, y1 - tangents[i + 1] * third];
    line += ` C${c1[0].toFixed(2)},${c1[1].toFixed(2)} ${c2[0].toFixed(2)},${c2[1].toFixed(2)} ${x1.toFixed(2)},${y1.toFixed(2)}`;
    for (let step = 0; step < 12; step++) {
      const t = step / 12;
      const u = 1 - t;
      samples.push([
        u * u * u * x0 + 3 * u * u * t * c1[0] + 3 * u * t * t * c2[0] + t * t * t * x1,
        u * u * u * y0 + 3 * u * u * t * c1[1] + 3 * u * t * t * c2[1] + t * t * t * y1
      ]);
    }
  }
  samples.push(points[count - 1]);
  const area = `${line} L${width.toFixed(2)},${height.toFixed(2)} L0,${height.toFixed(2)} Z`;
  return { line, area, samples };
};

const sampleAt = (samples: number[][], x: number) => {
  let index = 1;
  while (index < samples.length - 1 && samples[index][0] < x) index++;
  const [x0, y0] = samples[index - 1];
  const [x1, y1] = samples[index];
  const t = x1 === x0 ? 0 : clamp((x - x0) / (x1 - x0), 0, 1);
  return y0 + (y1 - y0) * t;
};

const AnalyticsVisual = () => {
  const chartRef = useRef<HTMLDivElement>(null);
  const plotRef = useRef<HTMLDivElement>(null);
  const scrubRef = useRef<HTMLSpanElement>(null);
  const dotRef = useRef<HTMLSpanElement>(null);
  const valueRef = useRef<HTMLSpanElement>(null);
  const noteRef = useRef<HTMLSpanElement>(null);
  const [size, setSize] = useState<{ width: number; height: number } | null>(null);

  useIsomorphicLayoutEffect(() => {
    const plot = plotRef.current;
    if (!plot) return;
    const update = () => {
      const next = { width: plot.clientWidth, height: plot.clientHeight };
      setSize(previous =>
        previous && previous.width === next.width && previous.height === next.height ? previous : next
      );
    };
    update();
    if (typeof ResizeObserver === 'undefined') return undefined;
    const observer = new ResizeObserver(update);
    observer.observe(plot);
    return () => observer.disconnect();
  }, []);

  const shape = useMemo(
    () => (size && size.width > 4 && size.height > 4 ? curve(CHART, size.width, size.height) : null),
    [size]
  );

  const scrub = (event: ReactPointerEvent<HTMLDivElement>) => {
    const plot = plotRef.current;
    const chart = chartRef.current;
    const line = scrubRef.current;
    const dot = dotRef.current;
    const label = valueRef.current;
    const note = noteRef.current;
    if (!shape || !plot || !chart || !line || !dot || !label || !note) return;
    const rect = plot.getBoundingClientRect();
    const x = clamp(event.clientX - rect.left, 0, rect.width);
    const y = sampleAt(shape.samples, x);
    const position = (x / Math.max(1, rect.width)) * (CHART.length - 1);
    const index = Math.floor(position);
    const next = Math.min(CHART.length - 1, index + 1);
    const value = CHART[index] + (CHART[next] - CHART[index]) * (position - index);
    chart.dataset.scrub = '';
    line.style.transform = `translateX(${x.toFixed(1)}px)`;
    dot.style.transform = `translateY(${y.toFixed(1)}px)`;
    label.textContent = `${value.toFixed(1)}k`;
    note.textContent = `Oct ${Math.round(position) + 1}`;
  };

  const rest = () => {
    if (chartRef.current) delete chartRef.current.dataset.scrub;
    if (valueRef.current) valueRef.current.textContent = `${CHART[CHART.length - 1].toFixed(1)}k`;
    if (noteRef.current) noteRef.current.textContent = '+18%';
  };

  return (
    <div ref={chartRef} className={CHART_CLASS} onPointerMove={scrub} onPointerDown={scrub} onPointerLeave={rest}>
      <div className={FIGURE_CLASS}>
        <span ref={valueRef} className={FIGURE_VALUE_CLASS}>
          {CHART[CHART.length - 1].toFixed(1)}k
        </span>
        <span ref={noteRef} className={FIGURE_NOTE_CLASS}>
          +18%
        </span>
      </div>
      <div ref={plotRef} className={PLOT_CLASS}>
        {shape && size && (
          <svg viewBox={`0 0 ${size.width} ${size.height}`} aria-hidden="true">
            <path className={CHART_AREA_CLASS} d={shape.area} />
            <path className={CHART_LINE_CLASS} d={shape.line} pathLength="1" />
          </svg>
        )}
        <span ref={scrubRef} className={SCRUB_CLASS}>
          <span ref={dotRef} className={SCRUB_DOT_CLASS} />
        </span>
      </div>
    </div>
  );
};

const BARS = [42, 58, 49, 71, 63, 88, 76];

const DashboardVisual = () => (
  <div className={BARS_CLASS}>
    <div className={FIGURE_CLASS}>
      <span className={FIGURE_VALUE_CLASS}>$48.2k</span>
      <span className={FIGURE_NOTE_CLASS}>Weekly</span>
    </div>
    <div className={BARS_PLOT_CLASS}>
      {BARS.map((height, index) => (
        <span
          key={index}
          className={BAR_CLASS}
          data-peak={height === Math.max(...BARS) ? '' : undefined}
          style={vars({ '--h': height / 100, '--i': index })}
        />
      ))}
    </div>
  </div>
);

const ARROW = (
  <svg width="16" height="18" viewBox="0 0 16 18" aria-hidden="true">
    <path
      d="M2.2 1.6 13.4 9.9c.5.4.3 1.2-.4 1.3l-4.6.6-2.2 4.2c-.3.6-1.2.5-1.4-.1L1.2 2.4c-.2-.6.5-1.1 1-.8Z"
      strokeWidth="1.2"
      strokeLinejoin="round"
    />
  </svg>
);

const CollaborationVisual = () => (
  <div className={COLLAB_CLASS}>
    <span className={DOC_TITLE_CLASS}>Launch plan</span>
    <div className={LINES_CLASS}>
      <span className={LINE_CLASS} style={vars({ '--w': '92%' })} />
      <span className={LINE_CLASS} style={vars({ '--w': '78%' })} />
      <span className={LINE_CLASS} style={vars({ '--w': '86%' })} />
      <span className={LINE_CLASS} style={vars({ '--w': '44%' })} />
      <span className={LINE_GAP_CLASS} style={vars({ '--w': '88%' })} />
      <span className={LINE_CLASS} style={vars({ '--w': '70%' })}>
        <span className={SELECTION_CLASS} style={vars({ '--from': '18%', '--span': '58%' })}>
          <span className={CARET_CLASS} />
        </span>
      </span>
      <span className={LINE_CLASS} style={vars({ '--w': '82%' })} />
    </div>
    <span
      className={CURSOR_PRIMARY_CLASS}
      style={vars({ '--x': '58%', '--y': '52%', '--i': 0, '--path': 'magic-bento-path-a' })}
    >
      {ARROW}
      <span className={NAME_PRIMARY_CLASS}>Maya</span>
    </span>
    <span
      className={CURSOR_SECONDARY_CLASS}
      style={vars({ '--x': '30%', '--y': '24%', '--i': 1, '--path': 'magic-bento-path-b' })}
    >
      {ARROW}
      <span className={NAME_SECONDARY_CLASS}>Leo</span>
    </span>
  </div>
);

const STEPS = [
  { label: 'Install', time: '8s' },
  { label: 'Build', time: '12s' },
  { label: 'Test', time: '48s' },
  { label: 'Deploy', time: '9s' }
];

const AutomationVisual = () => (
  <div className={FLOW_CLASS} style={vars({ '--n': STEPS.length })}>
    <div className={FLOW_TRIGGER_CLASS}>
      <span className={FLOW_GLYPH_CLASS}>
        <HugeiconsIcon icon={GitBranchIcon} size={15} strokeWidth={1.8} />
      </span>
      <span className={FLOW_COPY_CLASS}>
        <span className={FLOW_NAME_CLASS}>Push to main</span>
        <span className={FLOW_HASH_CLASS}>a1c9f3e</span>
      </span>
    </div>
    <ol className={STEPS_CLASS}>
      <span className={RAIL_CLASS} aria-hidden="true">
        <span className={RAIL_FILL_CLASS} />
      </span>
      {STEPS.map((step, index) => (
        <li key={step.label} className={STEP_CLASS} style={vars({ '--i': index })}>
          <span className={STATUS_CLASS}>
            <span className={PENDING_CLASS} />
            <span className={SPINNER_CLASS} />
            <span className={DONE_CLASS}>
              <HugeiconsIcon icon={Tick02Icon} size={11} strokeWidth={2.6} />
            </span>
          </span>
          {step.label}
          <span className={STEP_TIME_CLASS}>{step.time}</span>
        </li>
      ))}
    </ol>
  </div>
);

const APPS = [
  { icon: SlackIcon, x: '17%', y: '24%' },
  { icon: GithubIcon, x: '83%', y: '24%' },
  { icon: FigmaIcon, x: '17%', y: '78%' },
  { icon: NotionIcon, x: '83%', y: '78%' }
];

const IntegrationVisual = () => (
  <div className={HUB_CLASS}>
    <svg className={HUB_LINKS_CLASS} viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true">
      {APPS.map(app => (
        <line key={app.x + app.y} x1={parseFloat(app.x)} y1={parseFloat(app.y)} x2="50" y2="51" pathLength="1" />
      ))}
    </svg>
    {APPS.map((app, index) => (
      <span
        key={`packet-${index}`}
        className={PACKET_CLASS}
        style={vars({ '--x': app.x, '--y': app.y, '--i': index })}
      />
    ))}
    {APPS.map((app, index) => (
      <span
        key={app.x + app.y}
        className={HUB_NODE_CLASS}
        style={vars({ '--x': app.x, '--y': app.y, '--s': '26px', '--i': index + 1 })}
      >
        <HugeiconsIcon icon={app.icon} size={14} strokeWidth={1.8} />
      </span>
    ))}
    <span className={HUB_NODE_CLASS} style={vars({ '--x': '50%', '--y': '51%', '--s': '34px', '--i': 0 })}>
      <HugeiconsIcon icon={SparklesIcon} size={17} strokeWidth={1.8} />
    </span>
  </div>
);

const SETTINGS = [
  { icon: Key01Icon, label: 'SSO' },
  { icon: FingerPrintIcon, label: '2FA' }
];

const SecurityVisual = () => (
  <div className={SHIELD_CLASS}>
    {SETTINGS.map((setting, index) => (
      <div key={setting.label} className={SETTING_CLASS}>
        <HugeiconsIcon icon={setting.icon} size={14} strokeWidth={1.8} />
        <span className={SETTING_LABEL_CLASS}>{setting.label}</span>
        <span className={SWITCH_CLASS} style={vars({ '--i': index })} />
      </div>
    ))}
  </div>
);

export const VISUALS: Record<string, () => ReactNode> = {
  analytics: AnalyticsVisual,
  dashboard: DashboardVisual,
  collaboration: CollaborationVisual,
  automation: AutomationVisual,
  integration: IntegrationVisual,
  security: SecurityVisual
};
