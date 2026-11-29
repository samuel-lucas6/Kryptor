/*
    Kryptor: A simple, modern, and secure encryption and signing tool.
    Copyright (C) 2020-2025 Samuel Lucas

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program. If not, see https://www.gnu.org/licenses/.
*/

using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using Geralt;

namespace Kryptor;

public static class SymmetricKeyValidation
{
    public static Span<byte> GetEncryptionSymmetricKey(string symmetricKey)
    {
        if (string.IsNullOrEmpty(symmetricKey)) {
            return Span<byte>.Empty;
        }
        Span<byte> symmetricKeyBytes = GC.AllocateArray<byte>(Encoding.UTF8.GetMaxByteCount(symmetricKey.Length), pinned: true);
        int bytesEncoded = Encoding.UTF8.GetBytes(symmetricKey, symmetricKeyBytes);
        if (ConstantTime.Equals(symmetricKeyBytes[..bytesEncoded], " "u8)) {
            return GenerateKeyString();
        }
        if (symmetricKey.EndsWith(Constants.Base64Padding)) {
            CryptographicOperations.ZeroMemory(symmetricKeyBytes);
            return KeyString(symmetricKey);
        }

        if (File.Exists(symmetricKey)) {
            return ReadKeyfile(symmetricKey);
        }
        if (Directory.Exists(symmetricKey)) {
            Span<char> randomString = stackalloc char[Constants.RandomFileNameLength];
            SecureRandom.GenerateString(randomString, SecureRandom.AlphabeticChars);
            symmetricKey = Path.Combine(symmetricKey, randomString.ToString());
        }
        if (!symmetricKey.EndsWith(Constants.KeyfileExtension)) {
            symmetricKey += Constants.KeyfileExtension;
        }
        return File.Exists(symmetricKey) ? ReadKeyfile(symmetricKey) : GenerateKeyfile(symmetricKey);
    }

    public static Span<byte> GetDecryptionSymmetricKey(string symmetricKey)
    {
        if (string.IsNullOrEmpty(symmetricKey)) {
            return Span<byte>.Empty;
        }
        return symmetricKey.EndsWith(Constants.Base64Padding) ? KeyString(symmetricKey) : ReadKeyfile(symmetricKey);
    }

    private static Span<byte> GenerateKeyString()
    {
        Span<byte> key = GC.AllocateArray<byte>(ChaCha20.KeySize, pinned: true);
        SecureRandom.Fill(key);
        Span<byte> keyString = stackalloc byte[Constants.SymmetricKeyHeader.Length + key.Length];
        Spans.Concat(keyString, Constants.SymmetricKeyHeader, key);
        Span<char> encodedSymmetricKey = stackalloc char[Encodings.GetToBase64BufferSize(keyString)];
        Encodings.ToBase64(encodedSymmetricKey, keyString);
        DisplayMessage.SymmetricKey(encodedSymmetricKey.ToString());
        CryptographicOperations.ZeroMemory(keyString);
        return key;
    }

    private static Span<byte> GenerateKeyfile(string filePath)
    {
        try
        {
            var keyfileBytes = GC.AllocateArray<byte>(Constants.KeyfileLength, pinned: true);
            SecureRandom.Fill(keyfileBytes);
            File.WriteAllBytes(filePath, keyfileBytes);
            CryptographicOperations.ZeroMemory(keyfileBytes);
            File.SetAttributes(filePath, FileAttributes.ReadOnly);
            DisplayMessage.Keyfile(filePath);
            return ReadKeyfile(filePath);
        }
        catch (Exception ex) when (ExceptionFilters.FileAccess(ex))
        {
            DisplayMessage.FilePathException(filePath, ex.GetType().Name, "Unable to randomly generate a keyfile.");
            throw new UserInputException(ex.Message, ex);
        }
    }

    private static Span<byte> KeyString(string encodedSymmetricKey)
    {
        try
        {
            if (encodedSymmetricKey.Length != Constants.SymmetricKeyLength) {
                throw new ArgumentException(ErrorMessages.InvalidSymmetricKey);
            }
            Span<byte> symmetricKey = GC.AllocateArray<byte>(Encodings.GetFromBase64BufferSize(encodedSymmetricKey), pinned: true);
            Encodings.FromBase64(symmetricKey, encodedSymmetricKey);
            Span<byte> keyHeader = symmetricKey[..Constants.SymmetricKeyHeader.Length];
            if (!ConstantTime.Equals(keyHeader, Constants.SymmetricKeyHeader)) {
                throw new NotSupportedException("This isn't a symmetric key.");
            }
            return symmetricKey[Constants.SymmetricKeyHeader.Length..];
        }
        catch (Exception ex) when (ExceptionFilters.StringKey(ex))
        {
            DisplayMessage.Exception(ex.GetType().Name, ErrorMessages.InvalidSymmetricKey);
            throw new UserInputException(ex.Message, ex);
        }
    }

    private static Span<byte> ReadKeyfile(string keyfilePath)
    {
        try
        {
            Span<byte> hash = new byte[Constants.KeyfileLength];
            FileHandling.HashFile(hash, keyfilePath);
            return hash;
        }
        catch (Exception ex) when (ExceptionFilters.FileAccess(ex))
        {
            DisplayMessage.FilePathException(keyfilePath, ex.GetType().Name, "Unable to read the keyfile.");
            throw new UserInputException(ex.Message, ex);
        }
    }
}
