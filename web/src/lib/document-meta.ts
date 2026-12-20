import { useEffect } from 'react';

interface DocumentMetaOptions {
  title?: string | null;
  description?: string | null;
}

function upsertMetaTag(name: string, content: string): () => void {
  const existing = document.querySelector<HTMLMetaElement>(`meta[name="${name}"]`);
  if (existing) {
    const previous = existing.getAttribute('content');
    existing.setAttribute('content', content);
    return () => {
      if (previous === null) {
        existing.removeAttribute('content');
      } else {
        existing.setAttribute('content', previous);
      }
    };
  }

  const created = document.createElement('meta');
  created.setAttribute('name', name);
  created.setAttribute('content', content);
  document.head.appendChild(created);
  return () => {
    created.remove();
  };
}

export function useDocumentMeta({ title, description }: DocumentMetaOptions): void {
  useEffect(() => {
    const cleanups: Array<() => void> = [];

    if (title) {
      const previousTitle = document.title;
      document.title = title;
      cleanups.push(() => {
        document.title = previousTitle;
      });
    }

    if (description) {
      cleanups.push(upsertMetaTag('description', description));
    }

    return () => {
      for (const cleanup of cleanups) cleanup();
    };
  }, [title, description]);
}
