import { useQuery } from '@tanstack/react-query'
import { useEffect, useMemo } from 'react'

import { errorMessage } from '../api/client'
import { getDamagePhotoBlob } from '../api/endpoints'

/** A damage photo, downloaded with the operator's token; click opens it full size. */
export function DamagePhoto({ reportId, photoId, small = false }: { reportId: string; photoId: string; small?: boolean }) {
  const blob = useQuery({
    queryKey: ['damage-photo', reportId, photoId],
    queryFn: () => getDamagePhotoBlob(reportId, photoId),
    staleTime: Infinity, // photos never change
  })

  const url = useMemo(() => (blob.data ? URL.createObjectURL(blob.data) : null), [blob.data])
  useEffect(() => () => {
    if (url) URL.revokeObjectURL(url)
  }, [url])

  return (
    <figure className={`doc ${small ? 'thumb' : ''}`}>
      {url ? (
        <a href={url} target="_blank" rel="noreferrer" title="Open full size">
          <img src={url} alt="Damage" />
        </a>
      ) : (
        <div className="doc-placeholder">{blob.error ? errorMessage(blob.error) : 'Loading…'}</div>
      )}
    </figure>
  )
}
