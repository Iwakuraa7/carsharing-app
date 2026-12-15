import { useQuery } from '@tanstack/react-query'
import { useEffect, useMemo } from 'react'

import { errorMessage } from '../api/client'
import { getDocumentBlob } from '../api/endpoints'
import { DOCUMENT_LABELS, type DocumentType } from '../api/types'

/** Downloads a document photo with the admin's token and shows it; click opens it full size. */
export function DocumentImage({ userId, type }: { userId: string; type: DocumentType }) {
  const blob = useQuery({
    queryKey: ['document', userId, type],
    queryFn: () => getDocumentBlob(userId, type),
    staleTime: Infinity,
  })

  const url = useMemo(() => (blob.data ? URL.createObjectURL(blob.data) : null), [blob.data])
  useEffect(() => () => {
    if (url) URL.revokeObjectURL(url)
  }, [url])

  return (
    <figure className="doc">
      {url ? (
        <a href={url} target="_blank" rel="noreferrer" title="Open full size">
          <img src={url} alt={DOCUMENT_LABELS[type]} />
        </a>
      ) : (
        <div className="doc-placeholder">{blob.error ? errorMessage(blob.error) : 'Loading…'}</div>
      )}
      <figcaption>{DOCUMENT_LABELS[type]}</figcaption>
    </figure>
  )
}
