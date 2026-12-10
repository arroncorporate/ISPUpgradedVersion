window.PortalValidation = {
  required(value, label) {
    if (value == null || String(value).trim() === "") {
      throw new Error(`${label} is required.`);
    }
    return true;
  },
  allowedFile(file, extensions = [".pdf",".xls",".xlsx",".doc",".docx"]) {
    if (!file) return true;
    const name = file.name.toLowerCase();
    if (!extensions.some(ext => name.endsWith(ext))) {
      throw new Error(`Unsupported file type. Allowed: ${extensions.join(", ")}`);
    }
    return true;
  }
};
