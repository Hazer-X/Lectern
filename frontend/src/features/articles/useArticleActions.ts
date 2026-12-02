import { useState } from 'react'
import { errorMessage } from '../../api/client'
import {
  articleName,
  useDeleteArticle,
  useUpdateArticle,
  type ArticleChanges,
  type ArticleSummary,
} from './api'

/**
 * Archive, favorite and delete, as offered wherever an article is shown. Changes appear at once; when the server
 * refuses one, the article is shown as it was and `problem` says what failed.
 */
export function useArticleActions() {
  const update = useUpdateArticle()
  const remove = useDeleteArticle()
  const [problem, setProblem] = useState<string | null>(null)

  const change = (article: ArticleSummary, changes: ArticleChanges, action: string) => {
    setProblem(null)
    update.mutate(
      { id: article.id, changes },
      { onError: (error) => setProblem(refused(action, article, error)) },
    )
  }

  return {
    problem,
    toggleArchived: (article: ArticleSummary) =>
      change(
        article,
        { isArchived: !article.isArchived },
        article.isArchived ? 'move to the inbox' : 'archive',
      ),
    toggleFavorite: (article: ArticleSummary) =>
      change(
        article,
        { isFavorite: !article.isFavorite },
        article.isFavorite ? 'unfavorite' : 'favorite',
      ),
    /** Asks first. `onDeleted` runs once the server has deleted it. */
    confirmDelete: (article: ArticleSummary, onDeleted?: () => void) => {
      if (!window.confirm(`Delete “${articleName(article)}”? This can't be undone.`)) return
      setProblem(null)
      remove.mutate(article.id, {
        onSuccess: onDeleted,
        onError: (error) => setProblem(refused('delete', article, error)),
      })
    },
  }
}

function refused(action: string, article: ArticleSummary, error: unknown): string {
  return `Could not ${action} “${articleName(article)}”. ${errorMessage(error)}`
}
