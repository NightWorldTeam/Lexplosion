using Lexplosion.Global;
using Lexplosion.Logic.FileSystem.Models;
using Lexplosion.Logic.Network;
using Lexplosion.Logic.Network.Web;
using Lexplosion.Logic.Network.Web.Models;
using Lexplosion.Logic.Objects;
using Lexplosion.Tools;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Lexplosion.Logic.FileSystem
{
	public class WithDirectory
	{
		// TODO: во всём WithDirectory я заменяю элементы адресов директорий через replace. Не знаю как на винде, но на линуксе могут появиться проблемы, ведь replace заменяет подстроки в строке, а не только конечную подстроку
		public string DirectoryPath { get; private set; }
		public string InstancesPath { get => $"{DirectoryPath}/instances/"; }
		public string GetInstancePath(string instanceId) => $"{InstancesPath}{instanceId}/";

		public readonly ToServer ServerManager;

		internal WithDirectory(ToServer toServer)
		{
			ServerManager = toServer;
		}

		public void Create(string path)
		{
			try
			{
				path = path.Replace(@"\", "/");
				if (path[path.Length - 1] == '/')
				{
					path = path.TrimEnd('/');
				}

				DirectoryPath = path;

				if (Directory.Exists(DirectoryPath + "/temp"))
				{
					Directory.Delete(DirectoryPath + "/temp", true);
				}

				Runtime.DebugWrite("DirectoryPath: " + DirectoryPath);
				Directory.CreateDirectory(DirectoryPath + "/temp");
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite("path: " + path);
				Runtime.DebugWrite("Exception: " + ex);
			}
		}

		public void SetNewDirectory(string path)
		{
			if (TryCopyGameDirectory(path))
				ActivateDirectory(path);
		}

		/// <summary>
		/// Копирует игровые данные, не меняя рабочую директорию до успешного завершения.
		/// </summary>
		internal bool TryCopyGameDirectory(string path)
		{
			try
			{
				string source = Path.GetFullPath(DirectoryPath).TrimEnd('\\', '/');
				string target = Path.GetFullPath(path).TrimEnd('\\', '/');
				if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
					return true;

				// Не допускаем копирование в родительскую или вложенную директорию.
				if (target.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
					source.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
					return false;

				if (Directory.Exists(target) && !DirectoryHelper.IsDirectoryEmpty(target))
					return false;

				Directory.CreateDirectory(target);
				return CopyDirectory(source, target);
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite("Не удалось скопировать игровой каталог: " + ex);
				return false;
			}
		}

		internal void ActivateDirectory(string path)
		{
			DirectoryPath = path.Replace('\\', '/').TrimEnd('/');
		}

		/// <summary>
		/// Определяет допустимую директорию для хранения файлов, на основе директори path.
		/// </summary>
		/// <param name="path">Директория, в которой должна быть создана папка для хранения файлов</param>
		/// <returns>
		/// Если внутри path нету папки lexplosion, то будет возвращена path/lexplosion.
		/// Если есть, то будет добавлена номерная метка (например path/lexplosion_1)
		/// </returns>
		public string CreateValidPath(string path)
		{
			path += "/" + LaunсherSettings.GAME_FOLDER_NAME;
			string path_ = path;
			int i = 1;
			while (Directory.Exists(path_))
			{
				path_ = path + "_" + i;
				i++;
			}

			return path_;
		}

		private Random random = new Random();

		public string CreateTempDir() // TODO: пр использовании этого метода разными потоками может создаться одна папка на два вызова. Так же сделать try
		{
			string dirName = DirectoryPath + "/temp";
			string dirName_ = dirName;

			const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

			do
			{
				dirName_ = dirName + "/" + new string(Enumerable.Repeat(chars, 10).Select(s => s[random.Next(s.Length)]).ToArray());
			} while (Directory.Exists(dirName_));

			Directory.CreateDirectory(dirName_);

			return (dirName_ + "/").Replace("//", "/");
		}

		/// <summary>
		/// Создает папку по указанному адресу.
		/// </summary>
		/// <param name="name">Адрес, по которому должна быть создана папка.</param>
		/// <returns>Вовзращает имя созданной папки. может отличаться от параметра name, ведь такая папка может уже существовтаь и нужно будет добавить символы в имя.</returns>
		public string CreateFolder(string name)
		{
			try
			{
				string dirName = name, dirName_ = name;
				int i = 0;
				while (Directory.Exists(dirName))
				{
					dirName = dirName_ + "_" + i;
					i++;
				}

				Directory.CreateDirectory(dirName);

				return dirName;
			}
			catch
			{
				return null;
			}
		}

		public bool CopyDirectory(string from, string to)
		{
			try
			{
				from = Path.GetFullPath(from).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
				to = Path.GetFullPath(to).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
				Directory.CreateDirectory(to);

				foreach (string dirPath in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
				{
					Directory.CreateDirectory(Path.Combine(to, dirPath.Substring(from.Length)));
				}

				foreach (string sourcePath in Directory.GetFiles(from, "*.*", SearchOption.AllDirectories))
				{
					File.Copy(sourcePath, Path.Combine(to, sourcePath.Substring(from.Length)), true);
				}

				return true;
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite("Ошибка копирования каталога: " + ex);
				return false;
			}
		}

		public DownloadFileResult InstallZipContent(string url, string fileName, string path, TaskArgs taskArgs, IReadOnlyDictionary<string, string> headers)
		{
            path = DirectoryPath + "/" + path;
			string tempDir = CreateTempDir();

			var result = DownloadFile(url, fileName, tempDir, taskArgs, headers);
            if (!result.IsSucces)
			{
				return result;
			}

			try
			{
				string unzipPath = tempDir + "unzip/";
				Directory.CreateDirectory(unzipPath);
				ZipFile.ExtractToDirectory(tempDir + fileName, unzipPath);

				DirectoryInfo[] directories = (new DirectoryInfo(unzipPath)).GetDirectories();
				foreach (DirectoryInfo directoryInfo in directories)
				{
					string dirName = directoryInfo.Name;
					string resultFolder = CreateFolder(path + "/" + dirName);

					foreach (string dirPath in Directory.GetDirectories(directoryInfo.FullName, "*", SearchOption.AllDirectories))
						Directory.CreateDirectory(dirPath.Replace(directoryInfo.FullName, resultFolder));

					foreach (string newPath in Directory.GetFiles(directoryInfo.FullName, "*.*", SearchOption.AllDirectories))
						File.Copy(newPath, newPath.Replace(directoryInfo.FullName, resultFolder), true);
				}
			}
			catch
			{
                return DownloadFileResult.HandleError();
            }
			finally
			{
				try
				{
					Directory.Delete(tempDir, true);
				}
				catch { }
			}

			return result;
		}

		/// <summary>
		/// Заменяет файл только после получения нового содержимого. Оба файла должны находиться на одном томе.
		/// </summary>
		internal static void ReplaceDownloadedFile(string source, string destination)
		{
			if (File.Exists(destination))
				File.Replace(source, destination, null);
			else
				File.Move(source, destination);
		}

		public DownloadFileResult InstallFile(string url, string fileName, string path, TaskArgs taskArgs, IReadOnlyDictionary<string, string> headers = null)
		{
			Runtime.DebugWrite("INSTALL " + url);

			string tempDir = null;
			try
			{
				tempDir = CreateTempDir();
				string destination = DirectoryPath + "/" + path + "/" + fileName;
				Directory.CreateDirectory(Path.GetDirectoryName(destination));

				var result = DownloadFile(url, fileName, tempDir, taskArgs, headers);
				if (result.IsSucces)
				{
					taskArgs.CancelToken.ThrowIfCancellationRequested();
					ReplaceDownloadedFile(tempDir + fileName, destination);
				}

				return result;
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite($"Downloading error fileName: {fileName}, path: {path}, gamePath: {DirectoryPath}, url: {url}, Exception:" + ex);
				return DownloadFileResult.HandleError();
			}
			finally
			{
				if (tempDir != null)
					DelDirectory(tempDir);
			}
		}

		public async Task<DownloadFileResult> DownloadFileAsync(string url, string savePath, TaskArgs taskArgs, IReadOnlyDictionary<string, string>? headers)
		{
			Runtime.DebugWrite($"Start Download url: {url}, savePath: {savePath}");

			try
			{
				using (HttpResponseMessage response = await ServerManager.GetResponse(url, HttpCompletionOption.ResponseHeadersRead, taskArgs.CancelToken, headers))
				{
					response.EnsureSuccessStatusCode();

					long? contentLength = response.Content.Headers.ContentLength;

					using (var stream = await response.Content.ReadAsStreamAsync())
					{
						using (var fileStream = File.Create(savePath))
						{
							byte[] buffer = new byte[8 * 1024];
							long bytesRead = 0;
							int bytesReadTotal = 0;

							var source = CancellationTokenSource.CreateLinkedTokenSource(taskArgs.CancelToken);
							var readToken = source.Token;
							source.Token.Register(() => stream.Close());
							source.CancelAfter(TimeSpan.FromSeconds(20));

							int bytesReadThisTime;
							while (!readToken.IsCancellationRequested && (bytesReadThisTime = await stream.ReadAsync(buffer, 0, buffer.Length, readToken)) != 0)
							{
								source.CancelAfter(Timeout.InfiniteTimeSpan);

								await fileStream.WriteAsync(buffer, 0, bytesReadThisTime);
								bytesRead += bytesReadThisTime;
								bytesReadTotal += bytesReadThisTime;

								if (contentLength.HasValue)
								{
									double percentage = ((double)bytesRead) / contentLength.Value * 100;
									taskArgs.PercentHandler((int)percentage);
								}

								if (bytesReadTotal < 64 * 1024)
								{
                                    source.CancelAfter(TimeSpan.FromSeconds(20));
                                }
								else
								{
                                    source.CancelAfter(TimeSpan.FromMinutes(1));
                                }
							}

							readToken.ThrowIfCancellationRequested();
							taskArgs.PercentHandler(100);
						}

						return DownloadFileResult.Success(response.StatusCode);
					}
				}
			}
			catch (HttpRequestException ex)
			{
                HttpStatusCode? httpStatus = null;

                Runtime.DebugWrite("Downloading error " + savePath + " " + url + " " + ex);
				if (ex.Data.Contains("StatusCode")) httpStatus = (HttpStatusCode)ex.Data["StatusCode"];

                return DownloadFileResult.DownloadError(httpStatus);
            }
			catch (WebException ex)
			{
				Runtime.DebugWrite("Downloading error " + savePath + " " + url + " " + ex);
                return DownloadFileResult.DownloadError((ex.Response as HttpWebResponse)?.StatusCode);
            }
			catch (Exception ex)
			{
				Runtime.DebugWrite("Downloading error " + savePath + " " + url + " " + ex);

				if (url.StartsWith(LaunсherSettings.URL.Base))
				{
					ServerManager.ChangeToMirrorMode();
				}

                return DownloadFileResult.NetworkError();
            }
		}

		public DownloadFileResult DownloadFile(string url, string fileName, string tempDir, TaskArgs taskArgs, IReadOnlyDictionary<string, string> headers = null)
		{
			DelFile(tempDir + fileName);
			return DownloadFileAsync(url, tempDir + fileName, taskArgs, headers).Result;
		}

		/// <summary>
		/// Удаляет файл, если он существует.
		/// </summary>
		/// <param name="file">Имя файла.</param>
		public void DelFile(string file)
		{
			try
			{
				if (File.Exists(file))
				{
					File.Delete(file);
				}
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite("Exception: " + ex);
			}
		}

		public void DelDirectory(string path)
		{
			try
			{
				if (Directory.Exists(path))
				{
					Directory.Delete(path, true);
				}
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite("Exception: " + ex);
			}
		}

		public ExportResult ExportInstance(string instanceId, List<string> filesList, string exportFile, string infoFileContent, string logoPath = null)
		{
			// TODO: удалять временную папку в конце
			string targetDir = CreateTempDir() + instanceId + "-export"; //временная папка, куда будем копировать все файлы
			string srcDir = InstancesPath + instanceId;

			try
			{
				if (Directory.Exists(targetDir))
				{
					Directory.Delete(targetDir, true);
				}
			}
			catch
			{
				return ExportResult.TempPathError;
			}

			foreach (string dirUnit_ in filesList)
			{
				string dirUnit = dirUnit_.Replace(@"\", "/"); //адрес исходного файла
				string target = dirUnit.Replace(srcDir, targetDir + "/files"); //адрес этого файла во временной папке
				string finalPath = target.Substring(0, target.LastIndexOf("/")); //адрес временной папки, где будет храниться этот файл

				try
				{
					if (!Directory.Exists(finalPath))
					{
						Directory.CreateDirectory(finalPath);
					}
				}
				catch
				{
					return ExportResult.TempPathError;
				}

				if (File.Exists(dirUnit))
				{
					try
					{
						if (File.Exists(target))
						{
							File.Delete(target);
						}

						File.Copy(dirUnit, target);
					}
					catch (Exception e)
					{
						Runtime.DebugWrite("FileCopyError exception " + e);
						return ExportResult.FileCopyError;
					}
				}
				else
				{
					Runtime.DebugWrite("File not exists " + dirUnit);
					return ExportResult.FileCopyError;
				}
			}

			if (logoPath != null)
			{
				try
				{
					if (File.Exists(logoPath)) File.Copy(logoPath, targetDir + "/logo.png");
				}
				catch { }
			}

			try
			{
				File.WriteAllText(targetDir + "/instanceInfo.json", infoFileContent);
			}
			catch
			{
				try { Directory.Delete(targetDir, true); } catch { }
				return ExportResult.InfoFileError;
			}

			try
			{
				DelFile(exportFile);
				ZipFile.CreateFromDirectory(targetDir, exportFile);
				Directory.Delete(targetDir, true);

				return ExportResult.Successful;
			}
			catch
			{
				try { Directory.Delete(targetDir, true); } catch { }
				return ExportResult.ZipFileError;
			}
		}

		public InstanceInit UnzipInstance(string zipFile, out string resultingDirectory)
		{
			resultingDirectory = CreateTempDir() + "import/";

			try
			{
				if (!Directory.Exists(resultingDirectory))
				{
					Directory.CreateDirectory(resultingDirectory);
				}
				else
				{
					Directory.Delete(resultingDirectory, true);
				}
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite("Exception " + ex);
				return InstanceInit.DirectoryCreateError;
			}

			try
			{
				ZipFile.ExtractToDirectory(zipFile, resultingDirectory);
			}
			catch
			{
				Directory.Delete(resultingDirectory, true);

				return InstanceInit.ZipFileOpenError;
			}

			return InstanceInit.Successful;
		}

		public InstanceInit MoveUnpackedInstance(string instanceId, string unzipPath)
		{
			string addr = unzipPath + "files/";
			string targetDir = InstancesPath + instanceId + "/";

			try
			{
				IEnumerable<string> allFiles = Directory.EnumerateFiles(addr, "*", SearchOption.AllDirectories);
				foreach (string fileName in allFiles)
				{
					string targetFileName = fileName.Replace(addr, targetDir);
					string dirName = Path.GetDirectoryName(targetFileName);

					if (!Directory.Exists(dirName))
					{
						Directory.CreateDirectory(dirName);
					}

					File.Copy(fileName, targetFileName);
				}
			}
			catch (Exception ex)
			{
				try
				{
					Directory.Delete(unzipPath, true);
				}
				catch { }
				Runtime.DebugWrite("Exception " + ex);

				return InstanceInit.MoveFilesError;
			}

			try
			{
				Directory.Delete(unzipPath, true);
			}
			catch { }

			return InstanceInit.Successful;
		}

		public FileRecvResult ReceiveFile(FileReceiver reciver, out string file)
		{
			string tempDir = CreateTempDir();
			file = tempDir + "archive.zip";

			return reciver.StartDownload(file);
		}

		public List<byte[]> LoadMcScreenshots(string instanceId)
		{
			string[] files;
			List<byte[]> screenshot = new List<byte[]>();

			try
			{
				if (Directory.Exists(InstancesPath + instanceId + "/screenshots"))
				{
					files = Directory.GetFiles(InstancesPath + instanceId + "/screenshots");
				}
				else
				{
					return screenshot;
				}
			}
			catch
			{
				return screenshot;
			}

			try
			{
				foreach (string file in files)
				{
					using (FileStream fstream = File.OpenRead(file))
					{
						byte[] fileBytes = new byte[fstream.Length];
						fstream.Read(fileBytes, 0, fileBytes.Length);
						fstream.Close();

						screenshot.Add(fileBytes);
					}
				}

				return screenshot;
			}
			catch
			{
				return screenshot;
			}
		}

		/// <summary>
		/// Идентификатор сборки должен быть именем одной папки, а не путём.
		/// </summary>
		internal static bool IsValidInstanceId(string instanceId)
		{
			return !string.IsNullOrWhiteSpace(instanceId) &&
				instanceId == instanceId.TrimEnd('.', ' ') &&
				instanceId.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
				!Path.IsPathRooted(instanceId);
		}

		public void DeleteInstance(string instanceId)
		{
			if (!IsValidInstanceId(instanceId))
			{
				Runtime.DebugWrite("Удаление сборки отменено: недопустимый идентификатор " + instanceId);
				return;
			}

			try
			{
				string path = InstancesPath + instanceId;
				if (Directory.Exists(path))
				{
					Directory.Delete(path, true);
				}
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite("Не удалось удалить файлы сборки " + instanceId + ": " + ex);
			}

			try
			{
				string path = DirectoryPath + "/instances-assets/" + instanceId;
				if (Directory.Exists(path))
				{
					Directory.Delete(path, true);
				}
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite("Не удалось удалить файлы сборки " + instanceId + ": " + ex);
			}
		}
	}
}
