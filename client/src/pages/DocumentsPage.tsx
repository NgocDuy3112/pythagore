import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState, type FormEvent } from 'react'
import { api, apiBlob, ApiError } from '../lib/api'
import { useAuth } from '../auth/AuthContext'

interface DocumentDto {
  id: number
  name: string
  mimeType: string
  sizeBytes: number
  visibility: string
  folderId: number | null
  folderName: string | null
  tags: string[]
  isOwner: boolean
  createdAt: string
}

interface FolderDto {
  id: number
  name: string
}

function readError(err: unknown): string {
  if (err instanceof ApiError) return err.serverMessage ?? `Lỗi ${err.status}`
  return 'Không kết nối được máy chủ'
}

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}

function fileIcon(mimeType: string): string {
  if (mimeType === 'application/pdf') return '📕'
  if (mimeType.startsWith('image/')) return '🖼️'
  if (mimeType === 'application/zip') return '🗜️'
  if (mimeType.includes('word')) return '📘'
  if (mimeType.includes('sheet') || mimeType.includes('excel')) return '📗'
  if (mimeType.includes('presentation') || mimeType.includes('powerpoint')) return '📙'
  return '📄'
}

const inputClass =
  'w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-1 focus:ring-indigo-500'

export function DocumentsPage() {
  const { user } = useAuth()
  const queryClient = useQueryClient()
  const canManage = user?.roles.some((r) => r === 'Teacher' || r === 'Admin') ?? false
  const fileInputRef = useRef<HTMLInputElement>(null)

  const [search, setSearch] = useState('')
  const [searchInput, setSearchInput] = useState('')
  const [selectedFolder, setSelectedFolder] = useState<number | null>(null)
  const [visibilityFilter, setVisibilityFilter] = useState('')
  const [tagFilter, setTagFilter] = useState('')
  const [error, setError] = useState<string | null>(null)

  const [showUpload, setShowUpload] = useState(false)
  const [uploadFile, setUploadFile] = useState<File | null>(null)
  const [uploadName, setUploadName] = useState('')
  const [uploadFolder, setUploadFolder] = useState('')
  const [uploadVisibility, setUploadVisibility] = useState('Owner')
  const [uploadTags, setUploadTags] = useState('')

  const [editing, setEditing] = useState<DocumentDto | null>(null)
  const [editName, setEditName] = useState('')
  const [editFolder, setEditFolder] = useState('')
  const [editVisibility, setEditVisibility] = useState('Owner')
  const [editTags, setEditTags] = useState('')

  const [preview, setPreview] = useState<{ doc: DocumentDto; url: string } | null>(null)
  const [newFolderName, setNewFolderName] = useState('')

  const docsQuery = useQuery({
    queryKey: ['documents', search, selectedFolder, visibilityFilter],
    queryFn: () => {
      const params = new URLSearchParams()
      if (search) params.set('q', search)
      if (selectedFolder !== null) params.set('folderId', String(selectedFolder))
      if (visibilityFilter) params.set('visibility', visibilityFilter)
      return api<DocumentDto[]>(`/api/documents?${params.toString()}`)
    },
  })

  const foldersQuery = useQuery({
    queryKey: ['folders'],
    queryFn: () => api<FolderDto[]>('/api/folders'),
  })

  const invalidate = () => {
    void queryClient.invalidateQueries({ queryKey: ['documents'] })
    void queryClient.invalidateQueries({ queryKey: ['folders'] })
  }

  const handleMutationError = (err: unknown) => setError(readError(err))

  const uploadMutation = useMutation({
    mutationFn: () => {
      if (!uploadFile) throw new Error('no file')
      const form = new FormData()
      form.append('file', uploadFile)
      if (uploadName.trim()) form.append('name', uploadName.trim())
      if (uploadFolder) form.append('folderId', uploadFolder)
      form.append('visibility', uploadVisibility)
      if (uploadTags.trim()) form.append('tags', uploadTags.trim())
      return api('/api/documents', { method: 'POST', body: form })
    },
    onSuccess: () => {
      invalidate()
      closeUpload()
      setError(null)
    },
    onError: handleMutationError,
  })

  const updateMutation = useMutation({
    mutationFn: () => {
      if (!editing) throw new Error('no doc')
      return api(`/api/documents/${editing.id}`, {
        method: 'PUT',
        body: JSON.stringify({
          name: editName.trim(),
          folderId: editFolder ? Number(editFolder) : null,
          visibility: editVisibility,
          tags: editTags,
        }),
      })
    },
    onSuccess: () => {
      invalidate()
      setEditing(null)
      setError(null)
    },
    onError: handleMutationError,
  })

  const deleteMutation = useMutation({
    mutationFn: (id: number) => api(`/api/documents/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      invalidate()
      setError(null)
    },
    onError: handleMutationError,
  })

  const createFolderMutation = useMutation({
    mutationFn: (name: string) => api('/api/folders', { method: 'POST', body: JSON.stringify({ name }) }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['folders'] })
      setNewFolderName('')
    },
    onError: handleMutationError,
  })

  const deleteFolderMutation = useMutation({
    mutationFn: (id: number) => api(`/api/folders/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      invalidate()
      setSelectedFolder(null)
    },
    onError: handleMutationError,
  })

  const closeUpload = () => {
    setShowUpload(false)
    setUploadFile(null)
    setUploadName('')
    setUploadFolder('')
    setUploadVisibility('Owner')
    setUploadTags('')
    if (fileInputRef.current) fileInputRef.current.value = ''
  }

  const openPreview = async (doc: DocumentDto) => {
    try {
      const blob = await apiBlob(`/api/documents/${doc.id}/content`)
      setPreview({ doc, url: URL.createObjectURL(blob) })
    } catch (err) {
      setError(readError(err))
    }
  }

  const closePreview = () => {
    if (preview) URL.revokeObjectURL(preview.url)
    setPreview(null)
  }

  const download = async (doc: DocumentDto) => {
    try {
      const blob = await apiBlob(`/api/documents/${doc.id}/content?download=true`)
      const url = URL.createObjectURL(blob)
      const anchor = document.createElement('a')
      anchor.href = url
      anchor.download = doc.name
      anchor.click()
      URL.revokeObjectURL(url)
    } catch (err) {
      setError(readError(err))
    }
  }

  const startEdit = (doc: DocumentDto) => {
    setEditing(doc)
    setEditName(doc.name)
    setEditFolder(doc.folderId ? String(doc.folderId) : '')
    setEditVisibility(doc.visibility)
    setEditTags(doc.tags.join(', '))
  }

  const submitSearch = (e: FormEvent) => {
    e.preventDefault()
    setSearch(searchInput.trim())
  }

  const submitUpload = (e: FormEvent) => {
    e.preventDefault()
    uploadMutation.mutate()
  }

  const docs = docsQuery.data ?? []
  const allTags = [...new Set(docs.flatMap((d) => d.tags))].sort()
  const visibleDocs = tagFilter ? docs.filter((d) => d.tags.includes(tagFilter)) : docs
  const canPreview = (doc: DocumentDto) =>
    doc.mimeType === 'application/pdf' || doc.mimeType.startsWith('image/')

  return (
    <div>
      <div className="mb-5 flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold">Kho tài liệu</h1>
          <p className="mt-1 text-sm text-slate-500">{docs.length} tài liệu</p>
        </div>
        {canManage && (
          <button
            onClick={() => { setShowUpload(true); setError(null) }}
            className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-500"
          >
            ↑ Tải lên
          </button>
        )}
      </div>

      {error && (
        <div className="mb-4 rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
          {error} <button className="underline" onClick={() => setError(null)}>đóng</button>
        </div>
      )}

      <div className="flex gap-6">
        <aside className="w-52 shrink-0">
          <button
            onClick={() => { setSelectedFolder(null); setTagFilter('') }}
            className={`mb-1 block w-full rounded-md px-3 py-2 text-left text-sm ${
              selectedFolder === null ? 'bg-indigo-50 font-medium text-indigo-700' : 'text-slate-600 hover:bg-slate-100'
            }`}
          >
            📂 Tất cả
          </button>
          {foldersQuery.data?.map((folder) => (
            <div key={folder.id} className="group flex items-center">
              <button
                onClick={() => setSelectedFolder(folder.id)}
                className={`flex-1 rounded-md px-3 py-2 text-left text-sm ${
                  selectedFolder === folder.id ? 'bg-indigo-50 font-medium text-indigo-700' : 'text-slate-600 hover:bg-slate-100'
                }`}
              >
                📁 {folder.name}
              </button>
              {canManage && (
                <button
                  onClick={() => deleteFolderMutation.mutate(folder.id)}
                  className="hidden pr-2 text-xs text-slate-400 hover:text-red-600 group-hover:block"
                  title="Xoá folder"
                >
                  ✕
                </button>
              )}
            </div>
          ))}
          {canManage && (
            <form
              onSubmit={(e) => {
                e.preventDefault()
                if (newFolderName.trim()) createFolderMutation.mutate(newFolderName.trim())
              }}
              className="mt-3 flex gap-1"
            >
              <input
                value={newFolderName}
                onChange={(e) => setNewFolderName(e.target.value)}
                placeholder="+ Folder mới"
                className="min-w-0 flex-1 rounded-md border border-slate-300 px-2 py-1.5 text-xs"
              />
            </form>
          )}
        </aside>

        <div className="min-w-0 flex-1">
          <div className="mb-3 flex flex-wrap gap-2">
            <form onSubmit={submitSearch}>
              <input
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
                placeholder="Tìm tài liệu…"
                className="w-56 rounded-md border border-slate-300 px-3 py-2 text-sm"
              />
            </form>
            <select
              value={visibilityFilter}
              onChange={(e) => setVisibilityFilter(e.target.value)}
              className="rounded-md border border-slate-300 px-3 py-2 text-sm"
            >
              <option value="">Mọi quyền xem</option>
              <option value="Public">Công khai</option>
              <option value="Owner">Riêng tư</option>
            </select>
            {allTags.map((tag) => (
              <button
                key={tag}
                onClick={() => setTagFilter(tagFilter === tag ? '' : tag)}
                className={`rounded-full px-3 py-1 text-xs font-medium ${
                  tagFilter === tag ? 'bg-indigo-600 text-white' : 'bg-slate-100 text-slate-600 hover:bg-slate-200'
                }`}
              >
                #{tag}
              </button>
            ))}
          </div>

          {docsQuery.isLoading && <p className="text-sm text-slate-400">Đang tải…</p>}

          <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
            {visibleDocs.map((doc) => (
              <div key={doc.id} className="rounded-xl border border-slate-200 bg-white p-4">
                <div className="flex items-start gap-3">
                  <span className="text-2xl">{fileIcon(doc.mimeType)}</span>
                  <div className="min-w-0 flex-1">
                    <div className="truncate font-medium" title={doc.name}>{doc.name}</div>
                    <div className="mt-0.5 text-xs text-slate-500">
                      {formatBytes(doc.sizeBytes)}
                      {doc.folderName && <> · 📁 {doc.folderName}</>}
                    </div>
                  </div>
                </div>
                <div className="mt-2 flex flex-wrap gap-1">
                  <span
                    className={`rounded-full px-2 py-0.5 text-xs ${
                      doc.visibility === 'Public' ? 'bg-emerald-100 text-emerald-700' : 'bg-slate-100 text-slate-500'
                    }`}
                  >
                    {doc.visibility === 'Public' ? 'Công khai' : 'Riêng tư'}
                  </span>
                  {doc.tags.map((tag) => (
                    <span key={tag} className="rounded-full bg-sky-50 px-2 py-0.5 text-xs text-sky-700">#{tag}</span>
                  ))}
                </div>
                <div className="mt-3 flex gap-3 text-xs font-medium">
                  {canPreview(doc) && (
                    <button onClick={() => openPreview(doc)} className="text-indigo-600 hover:underline">Xem</button>
                  )}
                  <button onClick={() => download(doc)} className="text-slate-600 hover:underline">Tải</button>
                  {doc.isOwner && canManage && (
                    <>
                      <button onClick={() => startEdit(doc)} className="text-slate-600 hover:underline">Sửa</button>
                      <button
                        onClick={() => {
                          if (window.confirm(`Xoá "${doc.name}"?`)) deleteMutation.mutate(doc.id)
                        }}
                        className="text-red-600 hover:underline"
                      >
                        Xoá
                      </button>
                    </>
                  )}
                </div>
              </div>
            ))}
          </div>

          {!docsQuery.isLoading && visibleDocs.length === 0 && (
            <p className="rounded-xl border border-dashed border-slate-300 p-8 text-center text-sm text-slate-400">
              Chưa có tài liệu nào{search ? ' khớp tìm kiếm' : ''}
            </p>
          )}
        </div>
      </div>

      {showUpload && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4" onClick={closeUpload}>
          <form
            onSubmit={submitUpload}
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-md rounded-xl bg-white p-5 shadow-xl"
          >
            <h2 className="mb-4 font-semibold">Tải tài liệu lên</h2>
            <input
              ref={fileInputRef}
              type="file"
              required
              onChange={(e) => {
                const file = e.target.files?.[0] ?? null
                setUploadFile(file)
                if (file) setUploadName(file.name)
              }}
              className="w-full text-sm"
            />
            <p className="mt-1 text-xs text-slate-500">
              PDF, ảnh, Office, ZIP, TXT · tối đa 50MB
            </p>
            <input
              value={uploadName}
              onChange={(e) => setUploadName(e.target.value)}
              placeholder="Tên hiển thị"
              className={`${inputClass} mt-3`}
            />
            <div className="mt-3 flex gap-3">
              <select value={uploadFolder} onChange={(e) => setUploadFolder(e.target.value)} className={inputClass}>
                <option value="">— Không folder —</option>
                {foldersQuery.data?.map((f) => (
                  <option key={f.id} value={f.id}>{f.name}</option>
                ))}
              </select>
              <select value={uploadVisibility} onChange={(e) => setUploadVisibility(e.target.value)} className={inputClass}>
                <option value="Owner">Riêng tư</option>
                <option value="Public">Công khai</option>
              </select>
            </div>
            <input
              value={uploadTags}
              onChange={(e) => setUploadTags(e.target.value)}
              placeholder="Tags, cách nhau bởi dấu phẩy (vd: hàm số, lớp10)"
              className={`${inputClass} mt-3`}
            />
            <div className="mt-4 flex justify-end gap-2">
              <button type="button" onClick={closeUpload} className="rounded-md px-4 py-2 text-sm text-slate-600 hover:bg-slate-100">
                Huỷ
              </button>
              <button
                type="submit"
                disabled={uploadMutation.isPending || !uploadFile}
                className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-500 disabled:opacity-50"
              >
                {uploadMutation.isPending ? 'Đang tải…' : 'Tải lên'}
              </button>
            </div>
          </form>
        </div>
      )}

      {editing && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4" onClick={() => setEditing(null)}>
          <form
            onSubmit={(e) => { e.preventDefault(); updateMutation.mutate() }}
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-md rounded-xl bg-white p-5 shadow-xl"
          >
            <h2 className="mb-4 font-semibold">Sửa tài liệu</h2>
            <input value={editName} onChange={(e) => setEditName(e.target.value)} className={inputClass} />
            <div className="mt-3 flex gap-3">
              <select value={editFolder} onChange={(e) => setEditFolder(e.target.value)} className={inputClass}>
                <option value="">— Không folder —</option>
                {foldersQuery.data?.map((f) => (
                  <option key={f.id} value={f.id}>{f.name}</option>
                ))}
              </select>
              <select value={editVisibility} onChange={(e) => setEditVisibility(e.target.value)} className={inputClass}>
                <option value="Owner">Riêng tư</option>
                <option value="Public">Công khai</option>
              </select>
            </div>
            <input
              value={editTags}
              onChange={(e) => setEditTags(e.target.value)}
              placeholder="Tags, cách nhau bởi dấu phẩy"
              className={`${inputClass} mt-3`}
            />
            <div className="mt-4 flex justify-end gap-2">
              <button type="button" onClick={() => setEditing(null)} className="rounded-md px-4 py-2 text-sm text-slate-600 hover:bg-slate-100">
                Huỷ
              </button>
              <button
                type="submit"
                disabled={updateMutation.isPending}
                className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-500 disabled:opacity-50"
              >
                Lưu
              </button>
            </div>
          </form>
        </div>
      )}

      {preview && (
        <div className="fixed inset-0 z-50 flex flex-col bg-black/70 p-4" onClick={closePreview}>
          <div className="mx-auto flex w-full max-w-5xl items-center justify-between pb-2" onClick={(e) => e.stopPropagation()}>
            <span className="truncate text-sm font-medium text-white">{preview.doc.name}</span>
            <div className="flex gap-3">
              <button onClick={() => download(preview.doc)} className="text-sm text-white/80 hover:text-white">Tải xuống</button>
              <button onClick={closePreview} className="text-sm text-white/80 hover:text-white">Đóng ✕</button>
            </div>
          </div>
          <div className="mx-auto w-full max-w-5xl flex-1 overflow-hidden rounded-lg bg-white" onClick={(e) => e.stopPropagation()}>
            {preview.doc.mimeType === 'application/pdf' ? (
              <iframe src={preview.url} title={preview.doc.name} className="h-full w-full" />
            ) : (
              <div className="flex h-full items-center justify-center p-4">
                <img src={preview.url} alt={preview.doc.name} className="max-h-full max-w-full object-contain" />
              </div>
            )}
          </div>
        </div>
      )}
    </div>
  )
}
