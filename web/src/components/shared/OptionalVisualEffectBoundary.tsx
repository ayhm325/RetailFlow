import { Component, type ErrorInfo, type ReactNode } from 'react';

interface OptionalVisualEffectBoundaryProps {
  children: ReactNode;
}

interface OptionalVisualEffectBoundaryState {
  hasError: boolean;
}

/**
 * Keeps optional visual effects from taking down primary application content
 * when a lazy-loaded canvas/WebGL chunk fails to download or render.
 */
export class OptionalVisualEffectBoundary extends Component<
  OptionalVisualEffectBoundaryProps,
  OptionalVisualEffectBoundaryState
> {
  state: OptionalVisualEffectBoundaryState = { hasError: false };

  static getDerivedStateFromError(): OptionalVisualEffectBoundaryState {
    return { hasError: true };
  }

  componentDidCatch(error: Error, info: ErrorInfo): void {
    if (import.meta.env.DEV) {
      console.error('Optional visual effect failed to load:', error, info.componentStack);
    }
  }

  render(): ReactNode {
    return this.state.hasError ? null : this.props.children;
  }
}
