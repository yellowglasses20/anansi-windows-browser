;;; anansi-windows.el --- Emacs client for Anansi Windows Browser -*- lexical-binding: t; -*-

(require 'json)
(require 'url)
(require 'subr-x)

(defgroup anansi-windows nil
  "Emacs client for the Anansi Windows Browser prototype."
  :group 'applications)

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

(provide 'anansi-windows)
;;; anansi-windows.el ends here
