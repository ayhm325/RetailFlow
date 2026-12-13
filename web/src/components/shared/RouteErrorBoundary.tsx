import { Component, type ErrorInfo, type ReactNode } from 'react';
import { AlertTriangle, RotateCcw } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';

interface RouteErrorBoundaryProps {
  children: ReactNode;
  resetKey: string;
  isAr: boolean;
}

interface RouteErrorBoundaryState {
  hasError: boolean;
}

export class RouteErrorBoundary extends Component<
  RouteErrorBoundaryProps,
  RouteErrorBoundaryState
> {
  state: RouteErrorBoundaryState = { hasError: false };

  static getDerivedStateFromError(): RouteErrorBoundaryState {
    return { hasError: true };
  }

  componentDidUpdate(prevProps: RouteErrorBoundaryProps): void {
    if (this.state.hasError && prevProps.resetKey !== this.props.resetKey) {
      this.setState({ hasError: false });
    }
  }

  componentDidCatch(error: Error, info: ErrorInfo): void {
    if (import.meta.env.DEV) {
      console.error('RouteErrorBoundary caught an error:', error, info.componentStack);
    }
  }

  private handleRetry = (): void => {
    this.setState({ hasError: false });
  };

  private handleReload = (): void => {
    window.location.reload();
  };

  render(): ReactNode {
    if (!this.state.hasError) {
      return this.props.children;
    }

    const { isAr } = this.props;

    return (
      <main className="mx-auto max-w-lg p-6" role="alert">
        <Card>
          <CardHeader>
            <div className="flex items-center gap-2 text-destructive">
              <AlertTriangle className="size-5 shrink-0" aria-hidden="true" />
              <CardTitle>
                {isAr ? 'تعذر تحميل هذه الصفحة' : 'Unable to load this page'}
              </CardTitle>
            </div>
            <CardDescription>
              {isAr
                ? 'حدث خطأ غير متوقع أثناء عرض الصفحة. يمكنك المحاولة مرة أخرى أو إعادة تحميل التطبيق.'
                : 'An unexpected error occurred while rendering this view. You can retry or reload the page.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="flex flex-wrap gap-2">
            <Button type="button" onClick={this.handleRetry}>
              <RotateCcw className="size-4" aria-hidden="true" />
              <span>{isAr ? 'إعادة المحاولة' : 'Try Again'}</span>
            </Button>
            <Button type="button" variant="outline" onClick={this.handleReload}>
              {isAr ? 'إعادة تحميل الصفحة' : 'Reload Page'}
            </Button>
          </CardContent>
        </Card>
      </main>
    );
  }
}
