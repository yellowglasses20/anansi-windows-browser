;;; anansi-windows.el --- Emacs client for Anansi Windows Browser -*- lexical-binding: t; -*-

(require 'json)
(require 'url)
(require 'subr-x)
(require 'org nil t)

(defgroup anansi-windows nil
  "Emacs client for the Anansi Windows Browser prototype."
  :group 'applications)

(defcustom anansi-windows-bookmarks-file
  (expand-file-name "anansi-bookmarks.org" user-emacs-directory)
  "Org file used to store Anansi Windows Browser bookmarks."
  :type 'file
  :group 'anansi-windows)

(defcustom anansi-windows-base-url "http://127.0.0.1:38123"
  "Base URL of the local Anansi Windows Browser API."
  :type 'string
  :group 'anansi-windows)

(defun anansi-windows--get-json (path)
  "GET PATH from the browser API and return parsed JSON."
  (let ((url (concat anansi-windows-base-url path)))
    (with-current-buffer (url-retrieve-synchronously url t t 5)
      (goto-char (point-min))
      (re-search-forward "\n\n" nil t)
      (let ((json-object-type 'alist)
            (json-array-type 'list)
            (json-key-type 'symbol))
        (json-read)))))

(defun anansi-windows-open-url (url)
  "Open URL in a new Anansi Windows Browser tab."
  (interactive "sURL: ")
  (anansi-windows--get-json
   (concat "/open?url=" (url-hexify-string url)))
  (message "Opened %s" url))

(defun anansi-windows-switch-tab ()
  "Switch Anansi Windows Browser tab with `completing-read'."
  (interactive)
  (let* ((tabs (anansi-windows--get-json "/tabs"))
         (candidates
          (mapcar (lambda (tab)
                    (cons (format "%s  %s"
                                  (alist-get 'title tab)
                                  (alist-get 'url tab))
                          (alist-get 'index tab)))
                  tabs))
         (choice (completing-read "Tab: " candidates nil t))
         (index (cdr (assoc choice candidates))))
    (anansi-windows--get-json (format "/switch?index=%s" index))
    (message "Switched to %s" choice)))

(defun anansi-windows-insert-org-link ()
  "Insert the current browser page as an Org link."
  (interactive)
  (let* ((current (anansi-windows--get-json "/current"))
         (title (alist-get 'title current))
         (url (alist-get 'url current)))
    (insert (format "[[%s][%s]]" url (if (string-empty-p title) url title)))))

(defun anansi-windows-history ()
  "Open a page from Anansi Windows Browser history."
  (interactive)
  (let* ((history (anansi-windows--get-json "/history"))
         (candidates
          (mapcar (lambda (item)
                    (cons (format "%s  %s"
                                  (alist-get 'Title item)
                                  (alist-get 'Url item))
                          (alist-get 'Url item)))
                  history))
         (choice (completing-read "History: " candidates nil t))
         (url (cdr (assoc choice candidates))))
    (anansi-windows-open-url url)))

(defun anansi-windows-show-hints ()
  "Show numbered hints on links and controls in the current page."
  (interactive)
  (anansi-windows--get-json "/hints")
  (message "Hints shown"))


(defun anansi-windows-toggle-key-guide ()
  "Toggle the which-key style key guide in the browser window."
  (interactive)
  (let ((result (anansi-windows--get-json "/key-guide")))
    (message "Key guide %s" (if (alist-get 'visible result) "shown" "hidden"))))

(defun anansi-windows-search-page (query)
  "Search QUERY in the current browser page from the minibuffer."
  (interactive "sSearch page: ")
  (anansi-windows--get-json
   (concat "/search?q=" (url-hexify-string query)))
  (message "Searching for %s" query))

(defun anansi-windows-search-next ()
  "Move to the next match for the last page search."
  (interactive)
  (anansi-windows--get-json "/search-next")
  (message "Next match"))

(defun anansi-windows-tab-outline ()
  "Show open tabs as an Org outline buffer."
  (interactive)
  (let ((tabs (anansi-windows--get-json "/tabs"))
        (buffer (get-buffer-create "*Anansi Tabs*")))
    (with-current-buffer buffer
      (let ((inhibit-read-only t))
        (erase-buffer)
        (org-mode)
        (insert "* Anansi Tabs\n")
        (dolist (tab tabs)
          (insert (format "** %s%s\n   [[%s]]\n"
                          (if (alist-get 'active tab) "[active] " "")
                          (alist-get 'title tab)
                          (alist-get 'url tab))))))
    (pop-to-buffer buffer)))

(defun anansi-windows-bookmark-current ()
  "Save the current browser page to the Org bookmarks file."
  (interactive)
  (let* ((current (anansi-windows--get-json "/current"))
         (title (alist-get 'title current))
         (url (alist-get 'url current)))
    (with-current-buffer (find-file-noselect anansi-windows-bookmarks-file)
      (goto-char (point-max))
      (unless (bolp) (insert "\n"))
      (insert (format "* [[%s][%s]]\n" url (if (string-empty-p title) url title)))
      (save-buffer))
    (message "Bookmarked %s" title)))

(defun anansi-windows-open-bookmark ()
  "Open a bookmark from the Org bookmarks file."
  (interactive)
  (let (candidates)
    (when (file-exists-p anansi-windows-bookmarks-file)
      (with-temp-buffer
        (insert-file-contents anansi-windows-bookmarks-file)
        (goto-char (point-min))
        (while (re-search-forward "\\[\\[\\([^]]+\\)\\]\\[\\([^]]+\\)\\]\\]" nil t)
          (push (cons (match-string 2) (match-string 1)) candidates))))
    (if (null candidates)
        (message "No bookmarks in %s" anansi-windows-bookmarks-file)
      (let* ((choice (completing-read "Bookmark: " candidates nil t))
             (url (cdr (assoc choice candidates))))
        (anansi-windows-open-url url)))))

(defun anansi-windows-downloads ()
  "Show downloads in an Emacs buffer."
  (interactive)
  (let ((downloads (anansi-windows--get-json "/downloads"))
        (buffer (get-buffer-create "*Anansi Downloads*")))
    (with-current-buffer buffer
      (let ((inhibit-read-only t))
        (erase-buffer)
        (insert "Anansi Downloads\n\n")
        (if (null downloads)
            (insert "No downloads yet.\n")
          (dolist (item downloads)
            (insert (format "%s  %s  %s/%s bytes\n  %s\n"
                            (alist-get 'State item)
                            (alist-get 'FileName item)
                            (alist-get 'BytesReceived item)
                            (alist-get 'TotalBytes item)
                            (alist-get 'Url item))))))
      (special-mode))
    (pop-to-buffer buffer)))


(defun anansi-windows-scroll-down ()
  "Scroll the current browser page down."
  (interactive)
  (anansi-windows--get-json "/scroll?amount=600")
  (message "Scrolled down"))

(defun anansi-windows-scroll-up ()
  "Scroll the current browser page up."
  (interactive)
  (anansi-windows--get-json "/scroll?amount=-600")
  (message "Scrolled up"))

(defun anansi-windows-scroll-page-down ()
  "Scroll the current browser page down by a larger amount."
  (interactive)
  (anansi-windows--get-json "/scroll?amount=1000")
  (message "Scrolled page down"))

(defun anansi-windows-scroll-page-up ()
  "Scroll the current browser page up by a larger amount."
  (interactive)
  (anansi-windows--get-json "/scroll?amount=-1000")
  (message "Scrolled page up"))

(provide 'anansi-windows)
;;; anansi-windows.el ends here
